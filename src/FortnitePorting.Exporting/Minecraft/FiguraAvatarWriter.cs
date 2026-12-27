using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace FortnitePorting.Exporting.Minecraft;

/// <summary>
/// Creates local Figura avatars from generated Blockbench mesh data.
/// Figura loads a ZIP avatar containing avatar.json and one or more .bbmodel files.
/// </summary>
public static class FiguraAvatarWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    private static readonly HashSet<string> SupportedParentTypes = new(StringComparer.Ordinal)
    {
        "Head",
        "Body",
        "RightArm",
        "LeftArm",
        "RightLeg",
        "LeftLeg"
    };

    /// <summary>
    /// A face uses three or four vertex indices and one UV coordinate per corner.
    /// UVs are expressed in pixels in the combined texture atlas.
    /// </summary>
    public sealed record MeshFace(
        IReadOnlyList<int> VertexIndices,
        IReadOnlyList<Vector2> Uvs);

    /// <summary>
    /// Vertices must already be in Blockbench model coordinates, relative to
    /// the named Figura parent type (for example, Head or Body).
    /// </summary>
    public sealed record MeshPart(
        string Name,
        string ParentType,
        IReadOnlyList<Vector3> Vertices,
        IReadOnlyList<MeshFace> Faces);

    /// <summary>
    /// Builds a Blockbench 4.10 free-format project with native mesh elements.
    /// The one combined PNG texture is embedded into the project.
    /// </summary>
    public static byte[] BuildBlockbenchModel(
        string modelName,
        int textureWidth,
        int textureHeight,
        ReadOnlySpan<byte> texturePng,
        IReadOnlyCollection<MeshPart> parts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelName);
        ArgumentNullException.ThrowIfNull(parts);

        if (textureWidth is < 1 or > 8192 || textureHeight is < 1 or > 8192)
            throw new ArgumentOutOfRangeException(nameof(textureWidth), "Texture dimensions must be between 1 and 8192.");

        if (parts.Count == 0)
            throw new InvalidDataException("A Figura model must contain at least one mesh part.");

        var png = texturePng.ToArray();
        ValidatePng(png, textureWidth, textureHeight);

        var textureUuid = NewUuid();
        var groupedParts = parts
            .GroupBy(part => part.ParentType, StringComparer.Ordinal)
            .OrderBy(group => ParentTypeOrder(group.Key))
            .ToArray();

        foreach (var part in parts)
            ValidatePart(part);

        var elements = new List<object>();
        var groups = new List<object>();
        var outliner = new List<object>();

        foreach (var parentGroup in groupedParts)
        {
            var parentUuid = NewUuid();
            var elementIds = new List<string>();

            foreach (var part in parentGroup)
            {
                var elementUuid = NewUuid();
                elementIds.Add(elementUuid);
                elements.Add(CreateMeshElement(part, elementUuid));
            }

            // Figura detects special parent behaviour from the exact group name.
            groups.Add(new
            {
                name = parentGroup.Key,
                uuid = parentUuid,
                origin = new[] { 0f, 0f, 0f },
                rotation = new[] { 0f, 0f, 0f },
                shade = true,
                visibility = true,
                export = true
            });

            outliner.Add(new
            {
                uuid = parentUuid,
                isOpen = true,
                children = elementIds
            });
        }

        var textureSource = "data:image/png;base64," + Convert.ToBase64String(png);
        var model = new
        {
            meta = new
            {
                format_version = "4.10",
                model_format = "free",
                box_uv = false
            },
            name = modelName,
            resolution = new
            {
                width = textureWidth,
                height = textureHeight
            },
            elements,
            groups,
            outliner,
            textures = new[]
            {
                new
                {
                    uuid = textureUuid,
                    name = "Fortnite Outfit Atlas",
                    id = "fortnite_outfit",
                    path = "fortnite_outfit.png",
                    folder = "",
                    @namespace = "",
                    group = (string?)null,
                    width = textureWidth,
                    height = textureHeight,
                    uv_width = textureWidth,
                    uv_height = textureHeight,
                    mode = "bitmap",
                    visible = true,
                    saved = true,
                    internal_ = true,
                    source = textureSource
                }
            }
        };

        // Blockbench expects the texture flag to be named "internal", not "internal_".
        // Rename only that property after serializing the strongly typed anonymous object.
        var json = JsonSerializer.SerializeToNode(model, JsonOptions)
            ?? throw new InvalidDataException("Failed to serialize Blockbench model.");
        var texture = json["textures"]?[0] as System.Text.Json.Nodes.JsonObject
            ?? throw new InvalidDataException("Serialized model is missing its texture.");
        texture["internal"] = texture["internal_"]?.DeepClone();
        texture.Remove("internal_");

        return Encoding.UTF8.GetBytes(json.ToJsonString(JsonOptions));
    }

    /// <summary>
    /// Creates a Figura avatar ZIP. The supplied Blockbench project is stored
    /// at models/fortnite_outfit.bbmodel and its texture is already embedded.
    /// </summary>
    public static void WriteAvatar(
        string outputPath,
        string avatarName,
        ReadOnlySpan<byte> blockbenchModel,
        ReadOnlySpan<byte> iconPng = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(avatarName);

        if (!outputPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Figura avatars are exported as .zip files.", nameof(outputPath));

        ValidateBlockbenchModel(blockbenchModel);

        var icon = iconPng.ToArray();
        if (icon.Length > 0)
            ValidatePng(icon, null, null);

        var directory = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var temporaryPath = outputPath + ".tmp";
        try
        {
            using (var file = new FileStream(temporaryPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: false))
            {
                var metadata = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    name = avatarName,
                    description = "Imported from Fortnite Porting"
                }, JsonOptions);
                WriteEntry(archive, "avatar.json", metadata);
                WriteEntry(archive, "models/fortnite_outfit.bbmodel", blockbenchModel.ToArray());

                if (icon.Length > 0)
                    WriteEntry(archive, "avatar.png", icon);
            }

            File.Move(temporaryPath, outputPath, overwrite: true);
        }
        catch
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
            throw;
        }
    }

    private static object CreateMeshElement(MeshPart part, string elementUuid)
    {
        var vertexKeys = new string[part.Vertices.Count];
        var vertices = new Dictionary<string, float[]>(part.Vertices.Count, StringComparer.Ordinal);

        for (var index = 0; index < part.Vertices.Count; index++)
        {
            var key = "v" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            vertexKeys[index] = key;
            var point = part.Vertices[index];
            vertices.Add(key, [point.X, point.Y, point.Z]);
        }

        var faces = new Dictionary<string, object>(part.Faces.Count, StringComparer.Ordinal);
        for (var faceIndex = 0; faceIndex < part.Faces.Count; faceIndex++)
        {
            var face = part.Faces[faceIndex];
            var faceVertices = face.VertexIndices.Select(index => vertexKeys[index]).ToArray();
            var faceUvs = new Dictionary<string, float[]>(faceVertices.Length, StringComparer.Ordinal);

            for (var corner = 0; corner < faceVertices.Length; corner++)
            {
                var uv = face.Uvs[corner];
                faceUvs.Add(faceVertices[corner], [uv.X, uv.Y]);
            }

            faces.Add("f" + faceIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), new
            {
                vertices = faceVertices,
                uv = faceUvs,
                texture = 0
            });
        }

        return new
        {
            name = part.Name,
            type = "mesh",
            uuid = elementUuid,
            origin = new[] { 0f, 0f, 0f },
            rotation = new[] { 0f, 0f, 0f },
            shading = "smooth",
            visibility = true,
            export = true,
            vertices,
            faces
        };
    }

    private static void ValidatePart(MeshPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentException.ThrowIfNullOrWhiteSpace(part.Name);

        if (!SupportedParentTypes.Contains(part.ParentType))
            throw new InvalidDataException(
                $"Unsupported Figura parent type '{part.ParentType}'. Use Head, Body, RightArm, LeftArm, RightLeg, or LeftLeg.");

        if (part.Vertices.Count == 0 || part.Faces.Count == 0)
            throw new InvalidDataException($"Mesh part '{part.Name}' contains no geometry.");

        foreach (var vertex in part.Vertices)
        {
            if (!float.IsFinite(vertex.X) || !float.IsFinite(vertex.Y) || !float.IsFinite(vertex.Z))
                throw new InvalidDataException($"Mesh part '{part.Name}' contains a non-finite vertex.");
        }

        foreach (var face in part.Faces)
        {
            if (face.VertexIndices.Count is not (3 or 4))
                throw new InvalidDataException($"Mesh part '{part.Name}' contains a face that is not a triangle or quad.");

            if (face.Uvs.Count != face.VertexIndices.Count)
                throw new InvalidDataException($"Mesh part '{part.Name}' has a face with mismatched UV and vertex counts.");

            if (face.VertexIndices.Any(index => index < 0 || index >= part.Vertices.Count))
                throw new InvalidDataException($"Mesh part '{part.Name}' contains an out-of-range vertex index.");

            foreach (var uv in face.Uvs)
            {
                if (!float.IsFinite(uv.X) || !float.IsFinite(uv.Y))
                    throw new InvalidDataException($"Mesh part '{part.Name}' contains a non-finite UV coordinate.");
            }
        }
    }

    private static int ParentTypeOrder(string parentType) => parentType switch
    {
        "Head" => 0,
        "Body" => 1,
        "RightArm" => 2,
        "LeftArm" => 3,
        "RightLeg" => 4,
        "LeftLeg" => 5,
        _ => int.MaxValue
    };

    private static void ValidateBlockbenchModel(ReadOnlySpan<byte> model)
    {
        if (model.Length == 0)
            throw new InvalidDataException("The Blockbench model is empty.");

        using var document = JsonDocument.Parse(model.ToArray());
        var root = document.RootElement;

        if (!root.TryGetProperty("meta", out var meta) ||
            !meta.TryGetProperty("format_version", out var version) ||
            version.GetString() != "4.10")
            throw new InvalidDataException("The supplied model is not a Blockbench 4.10 project.");

        if (!root.TryGetProperty("elements", out var elements) || elements.GetArrayLength() == 0)
            throw new InvalidDataException("The Blockbench project contains no mesh elements.");

        if (!root.TryGetProperty("textures", out var textures) || textures.GetArrayLength() == 0)
            throw new InvalidDataException("The Blockbench project contains no embedded texture.");
    }

    private static void ValidatePng(byte[] png, int? expectedWidth, int? expectedHeight)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (png.Length < 24 || !png.AsSpan(0, 8).SequenceEqual(signature))
            throw new InvalidDataException("The avatar texture/icon must be a valid PNG image.");

        var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));

        if (expectedWidth.HasValue && width != expectedWidth.Value ||
            expectedHeight.HasValue && height != expectedHeight.Value)
            throw new InvalidDataException(
                $"PNG dimensions are {width}x{height}; expected {expectedWidth}x{expectedHeight}.");
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] bytes)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var output = entry.Open();
        output.Write(bytes, 0, bytes.Length);
    }

    private static string NewUuid() => Guid.NewGuid().ToString("D");
}
