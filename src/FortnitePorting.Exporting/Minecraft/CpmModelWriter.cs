using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace FortnitePorting.Exporting.Minecraft;

/// <summary>
/// Writes self-contained Customizable Player Models (.cpmmodel) files.
///
/// The binary layout follows CPM's ModelFile, IOHelper, ModelPartCubes,
/// ModelPartRootInfo, and ModelPartTexture implementations.
/// </summary>
public static class CpmModelWriter
{
    private const byte FileHeader = 0x53;
    private const int CpmCoordinateLimit = 48;
    private const int CoordinateDivisor = short.MaxValue / CpmCoordinateLimit;
    private const int DefaultCubeLimit = 256;
    private const int MaximumCubeLimit = short.MaxValue;
    private const int MaximumInlinePayloadBytes = 30 * 1024;

    private const byte EndPart = 0;
    private const byte TexturePart = 17;
    private const byte CubesPart = 21;
    private const byte RootInfoPart = 22;

    private const byte PlayerModelPartCustom = 6;

    /// <summary>
    /// CPM's PlayerModelParts enum order. CustomPart is a parent root,
    /// not a valid target for a RootInfo binding.
    /// </summary>
    public enum PlayerModelPart : byte
    {
        Head = 0,
        Body = 1,
        LeftArm = 2,
        RightArm = 3,
        LeftLeg = 4,
        RightLeg = 5,
        CustomPart = 6
    }

    /// <param name="Id">
    /// Stable source ID. IDs must be unique and at least 10. CPM does not
    /// serialize cube IDs directly, so the writer remaps them to 10 + index.
    /// </param>
    /// <param name="ParentId">
    /// Either a CPM root ID (0..6) or another cube's source ID.
    /// </param>
    /// <param name="TextureSize">
    /// Zero for a solid-color cube, otherwise the CPM UV scale byte.
    /// Use 1 for normal pixel UV coordinates.
    /// </param>
    public sealed record Cube(
        int Id,
        int ParentId,
        Vector3 Position,
        Vector3 RotationDegrees,
        Vector3 Size,
        Vector3 Offset,
        int TextureSize,
        int U,
        int V,
        uint Rgb = 0xFFFFFF,
        bool Hidden = false,
        Vector3? MeshScale = null,
        Vector3? Scale = null,
        float MinecraftScale = 0f);

    /// <summary>
    /// Moves a placeholder cube from the CustomPart root to a vanilla player
    /// part (head, body, arm, or leg) when CPM loads the model.
    /// The placeholder cube must be included in the cube collection.
    /// </summary>
    public sealed record RootBinding(
        int SourceCubeId,
        PlayerModelPart Part,
        bool Hidden = false,
        bool DisableVanillaAnimation = false);

    /// <summary>
    /// Builds a local, self-contained CPM model file. The supplied texture must
    /// be a PNG whose dimensions match textureWidth and textureHeight.
    /// </summary>
    public static byte[] Build(
        string modelName,
        string description,
        int textureWidth,
        int textureHeight,
        ReadOnlySpan<byte> texturePng,
        IReadOnlyCollection<Cube> cubes,
        IReadOnlyCollection<RootBinding>? roots = null,
        int maxCubeCount = DefaultCubeLimit)
    {
        ArgumentNullException.ThrowIfNull(modelName);
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(cubes);

        if (string.IsNullOrWhiteSpace(modelName))
            throw new ArgumentException("A model name is required.", nameof(modelName));

        ValidateUtf8Length(modelName, nameof(modelName));
        ValidateUtf8Length(description, nameof(description));

        if (textureWidth is < 1 or > 8192 || textureHeight is < 1 or > 8192)
            throw new ArgumentOutOfRangeException(nameof(textureWidth), "CPM texture dimensions must be between 1 and 8192.");

        if (maxCubeCount is < 1 or > MaximumCubeLimit)
            throw new ArgumentOutOfRangeException(nameof(maxCubeCount));

        if (cubes.Count > maxCubeCount)
            throw new InvalidDataException($"The model has {cubes.Count} cubes; the configured CPM limit is {maxCubeCount}.");

        var png = texturePng.ToArray();
        ValidatePng(png, textureWidth, textureHeight);

        var rootBindings = roots?.ToArray() ?? [];
        var orderedCubes = cubes.OrderBy(cube => cube.Id).ToArray();
        var idMap = BuildIdMap(orderedCubes);

        ValidateHierarchy(orderedCubes, idMap);
        ValidateRootBindings(rootBindings, orderedCubes, idMap);

        byte[] package;
        using (var packageStream = new MemoryStream())
        {
            WriteCubesPart(packageStream, orderedCubes, idMap);

            foreach (var root in rootBindings)
                WriteRootInfoPart(packageStream, root, idMap);

            WriteTexturePart(packageStream, textureWidth, textureHeight, png);
            WriteObjectBlock(packageStream, EndPart, static _ => { });

            package = packageStream.ToArray();
        }

        // CPM's own local ModelWriter uses a 30 KiB inline model-data buffer.
        // Stay within that format limit instead of producing an unusable file.
        if (package.Length > MaximumInlinePayloadBytes)
        {
            throw new InvalidDataException(
                $"The CPM model payload is {package.Length:N0} bytes. " +
                $"The self-contained .cpmmodel limit is {MaximumInlinePayloadBytes:N0} bytes.");
        }

        using var body = new MemoryStream();
        WriteUtf(body, modelName);
        WriteUtf(body, description);
        WriteByteArray(body, package);
        WriteVarInt(body, 0); // No overflow resource or external link.
        WriteVarInt(body, 0); // No model-list icon.

        var bodyBytes = body.ToArray();
        ushort checksum = 0;
        foreach (var value in bodyBytes)
            checksum = unchecked((ushort)(checksum + value));

        using var file = new MemoryStream();
        file.WriteByte(FileHeader);
        file.Write(bodyBytes);
        WriteUInt16BigEndian(file, checksum);
        return file.ToArray();
    }

    /// <summary>
    /// Creates a zero-size placeholder cube for a RootBinding.
    /// Its children should use this cube's Id as their ParentId.
    /// </summary>
    public static Cube CreateRootCube(
        int id,
        Vector3 position,
        Vector3 rotationDegrees)
    {
        return new Cube(
            Id: id,
            ParentId: PlayerModelPartCustom,
            Position: position,
            RotationDegrees: rotationDegrees,
            Size: Vector3.Zero,
            Offset: Vector3.Zero,
            TextureSize: 0,
            U: 0,
            V: 0);
    }

    private static Dictionary<int, int> BuildIdMap(IReadOnlyList<Cube> cubes)
    {
        var map = new Dictionary<int, int>(cubes.Count);
        for (var index = 0; index < cubes.Count; index++)
        {
            var id = cubes[index].Id;
            if (id < 10)
                throw new InvalidDataException($"Cube source ID {id} is reserved; cube IDs must be at least 10.");

            if (!map.TryAdd(id, index + 10))
                throw new InvalidDataException($"Duplicate cube source ID: {id}.");
        }

        return map;
    }

    private static void ValidateHierarchy(IReadOnlyList<Cube> cubes, IReadOnlyDictionary<int, int> idMap)
    {
        foreach (var cube in cubes)
        {
            if (cube.ParentId < 0 || cube.ParentId is > 6 and < 10)
                throw new InvalidDataException($"Cube {cube.Id} has invalid CPM root parent ID {cube.ParentId}.");

            if (cube.ParentId >= 10 && !idMap.ContainsKey(cube.ParentId))
                throw new InvalidDataException($"Cube {cube.Id} references missing parent cube {cube.ParentId}.");

            ValidateVector(cube.Position, $"cube {cube.Id} position");
            ValidateVector(cube.RotationDegrees, $"cube {cube.Id} rotation", coordinateLimit: null);
            ValidateVector(cube.Size, $"cube {cube.Id} size");
            ValidateVector(cube.Offset, $"cube {cube.Id} offset");

            if (cube.Size.X < 0 || cube.Size.Y < 0 || cube.Size.Z < 0)
                throw new InvalidDataException($"Cube {cube.Id} has a negative size.");

            if (cube.TextureSize is < 0 or > byte.MaxValue)
                throw new InvalidDataException($"Cube {cube.Id} has an invalid texture-size value.");

            if (cube.U < 0 || cube.V < 0)
                throw new InvalidDataException($"Cube {cube.Id} has negative texture coordinates.");

            if (!float.IsFinite(cube.MinecraftScale))
                throw new InvalidDataException($"Cube {cube.Id} has a non-finite Minecraft scale.");

            ValidateScale(cube.MeshScale ?? Vector3.One, $"cube {cube.Id} mesh scale");
            ValidateScale(cube.Scale ?? Vector3.One, $"cube {cube.Id} scale");
        }

        // CPM resolves parent links into a live tree. Reject cycles here rather
        // than writing a file that could fail during model resolution/rendering.
        // This is iterative so even a deeply nested input cannot overflow the stack.
        var parentById = cubes.ToDictionary(cube => cube.Id, cube => cube.ParentId);
        var visitState = new Dictionary<int, byte>(cubes.Count);

        foreach (var cube in cubes)
        {
            var path = new List<int>();
            var currentId = cube.Id;

            while (currentId >= 10 && !visitState.TryGetValue(currentId, out _))
            {
                visitState[currentId] = 1;
                path.Add(currentId);
                currentId = parentById[currentId];
            }

            if (currentId >= 10 && visitState[currentId] == 1)
                throw new InvalidDataException($"Cube hierarchy contains a cycle at cube {currentId}.");

            foreach (var visitedId in path)
                visitState[visitedId] = 2;
        }
    }

    private static void ValidateRootBindings(
        IReadOnlyList<RootBinding> roots,
        IReadOnlyList<Cube> cubes,
        IReadOnlyDictionary<int, int> idMap)
    {
        var seen = new HashSet<int>();
        var byId = cubes.ToDictionary(cube => cube.Id);

        foreach (var root in roots)
        {
            if ((byte)root.Part > (byte)PlayerModelPart.RightLeg)
                throw new InvalidDataException("RootInfo targets must be one of CPM's six vanilla player parts.");

            if (!seen.Add(root.SourceCubeId))
                throw new InvalidDataException($"Cube {root.SourceCubeId} has more than one RootInfo binding.");

            if (!idMap.ContainsKey(root.SourceCubeId) || !byId.TryGetValue(root.SourceCubeId, out var placeholder))
                throw new InvalidDataException($"Root binding references missing cube {root.SourceCubeId}.");

            if (placeholder.ParentId != PlayerModelPartCustom || !IsZero(placeholder.Size))
                throw new InvalidDataException(
                    $"Root placeholder {root.SourceCubeId} must be a zero-size cube parented to CPM CustomPart (6).");
        }
    }

    private static void WriteCubesPart(
        Stream output,
        IReadOnlyList<Cube> cubes,
        IReadOnlyDictionary<int, int> idMap)
    {
        WriteObjectBlock(output, CubesPart, block =>
        {
            WriteVarInt(block, cubes.Count);
            foreach (var cube in cubes)
            {
                var parentId = cube.ParentId >= 10 ? idMap[cube.ParentId] : cube.ParentId;
                WriteCube(block, cube, parentId);
            }
        });
    }

    private static void WriteCube(Stream output, Cube cube, int parentId)
    {
        var hasMesh = !IsZero(cube.Size);
        var hasTexture = hasMesh && cube.TextureSize != 0;
        var meshScale = cube.MeshScale ?? Vector3.One;
        var scale = cube.Scale ?? Vector3.One;
        var hasMeshScale = !IsOne(meshScale);
        var hasScale = !IsOne(scale);
        var uvScaled = hasTexture && cube.TextureSize != 1;
        var hasMinecraftScale = hasMesh && Math.Abs(cube.MinecraftScale) > 0.0001f;

        var flags = 0;
        if (hasMesh) flags |= 1 << 0;
        if (hasTexture) flags |= 1 << 1;
        if (cube.Hidden) flags |= 1 << 2;
        if (hasMeshScale) flags |= 1 << 3;
        if (uvScaled) flags |= 1 << 4;
        if (hasMinecraftScale) flags |= 1 << 5;
        if (hasScale) flags |= 1 << 6;

        output.WriteByte((byte)flags);
        WriteVarInt(output, parentId);
        WriteVarVector3(output, cube.Position);
        WriteAngles(output, cube.RotationDegrees);

        if (hasMesh)
        {
            WriteVarVector3(output, cube.Size);
            WriteVarVector3(output, cube.Offset);

            if (hasTexture)
            {
                if (uvScaled)
                    output.WriteByte((byte)cube.TextureSize);

                WriteVarInt(output, cube.U);
                WriteVarInt(output, cube.V);
            }
            else
            {
                output.WriteByte((byte)((cube.Rgb >> 16) & 0xFF));
                output.WriteByte((byte)((cube.Rgb >> 8) & 0xFF));
                output.WriteByte((byte)(cube.Rgb & 0xFF));
            }

            if (hasMinecraftScale)
                WriteFloat2(output, cube.MinecraftScale);
        }

        if (hasMeshScale)
            WriteVarVector3(output, meshScale);

        if (hasScale)
            WriteVarVector3(output, scale);
    }

    private static void WriteRootInfoPart(
        Stream output,
        RootBinding root,
        IReadOnlyDictionary<int, int> idMap)
    {
        WriteObjectBlock(output, RootInfoPart, block =>
        {
            const byte rootCreate = 1 << 1;
            const byte rootHidden = 1 << 0;
            const byte rootDisableVanilla = 1 << 4;

            var flags = rootCreate;
            if (root.Hidden) flags |= rootHidden;
            if (root.DisableVanillaAnimation) flags |= rootDisableVanilla;

            block.WriteByte(flags);
            block.WriteByte((byte)root.Part);
            WriteVarInt(block, idMap[root.SourceCubeId]);
        });
    }

    private static void WriteTexturePart(Stream output, int width, int height, byte[] png)
    {
        WriteObjectBlock(output, TexturePart, block =>
        {
            block.WriteByte(0); // TextureSheetType.SKIN
            WriteInt16BigEndian(block, width);
            WriteInt16BigEndian(block, height);
            WriteByteArray(block, png);
        });
    }

    private static void WriteObjectBlock(Stream output, byte partType, Action<Stream> writeBlock)
    {
        using var block = new MemoryStream();
        writeBlock(block);

        output.WriteByte(partType);
        WriteByteArray(output, block.ToArray());
    }

    private static void WriteUtf(Stream output, string value)
    {
        WriteByteArray(output, Encoding.UTF8.GetBytes(value));
    }

    private static void WriteByteArray(Stream output, byte[] value)
    {
        WriteVarInt(output, value.Length);
        output.Write(value);
    }

    private static void WriteVarInt(Stream output, int value)
    {
        if (value < 0)
            throw new ArgumentOutOfRangeException(nameof(value), "CPM VarInts in this writer must be non-negative.");

        var remaining = (uint)value;
        while ((remaining & 0xFFFFFF80u) != 0)
        {
            output.WriteByte((byte)((remaining & 0x7Fu) | 0x80u));
            remaining >>= 7;
        }

        output.WriteByte((byte)remaining);
    }

    private static void WriteSignedVarInt(Stream output, int value)
    {
        var negative = value < 0;
        var magnitude = negative ? (ulong)(-(long)value) : (ulong)value;
        var current = (byte)((magnitude & 0x3Fu) | (negative ? 0x40u : 0u));
        magnitude >>= 6;

        while (magnitude != 0)
        {
            output.WriteByte((byte)(current | 0x80));
            current = (byte)(magnitude & 0x7F);
            magnitude >>= 7;
        }

        output.WriteByte(current);
    }

    private static void WriteVarVector3(Stream output, Vector3 value)
    {
        WriteVarFloat(output, value.X);
        WriteVarFloat(output, value.Y);
        WriteVarFloat(output, value.Z);
    }

    private static void WriteVarFloat(Stream output, float value)
    {
        ValidateCoordinate(value, "vector component");
        var quantized = (int)(value * CoordinateDivisor);
        WriteSignedVarInt(output, quantized);
    }

    private static void WriteAngles(Stream output, Vector3 degrees)
    {
        WriteAngle(output, degrees.X);
        WriteAngle(output, degrees.Y);
        WriteAngle(output, degrees.Z);
    }

    private static void WriteAngle(Stream output, float degrees)
    {
        if (!float.IsFinite(degrees))
            throw new InvalidDataException("Rotation values must be finite.");

        var normalized = degrees % 360f;
        if (normalized < 0)
            normalized += 360f;

        var encoded = (ushort)Math.Clamp((int)(normalized / 360f * 65535f), 0, 65535);
        WriteUInt16BigEndian(output, encoded);
    }

    private static void WriteFloat2(Stream output, float value)
    {
        if (!float.IsFinite(value))
            throw new InvalidDataException("Scale values must be finite.");

        var scaled = (double)value * CoordinateDivisor;
        var clamped = Math.Clamp(scaled, (double)short.MinValue, (double)short.MaxValue);
        var encoded = (short)(int)clamped;
        WriteInt16BigEndian(output, encoded);
    }

    private static void WriteInt16BigEndian(Stream output, int value)
    {
        var encoded = unchecked((ushort)(short)value);
        WriteUInt16BigEndian(output, encoded);
    }

    private static void WriteUInt16BigEndian(Stream output, ushort value)
    {
        output.WriteByte((byte)(value >> 8));
        output.WriteByte((byte)value);
    }

    private static void ValidatePng(byte[] png, int expectedWidth, int expectedHeight)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (png.Length < 24 || !png.AsSpan(0, 8).SequenceEqual(signature))
            throw new InvalidDataException("The CPM skin texture must be a valid PNG image.");

        var width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
        if (width != expectedWidth || height != expectedHeight)
            throw new InvalidDataException(
                $"PNG dimensions are {width}x{height}, but {expectedWidth}x{expectedHeight} were supplied.");
    }

    private static void ValidateUtf8Length(string value, string parameterName)
    {
        if (Encoding.UTF8.GetByteCount(value) > short.MaxValue)
            throw new ArgumentException("The UTF-8 string is too long for CPM's model format.", parameterName);
    }

    private static void ValidateVector(Vector3 value, string description, int? coordinateLimit = CpmCoordinateLimit)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
            throw new InvalidDataException($"{description} must contain finite values.");

        if (coordinateLimit is { } limit &&
            (Math.Abs(value.X) > limit || Math.Abs(value.Y) > limit || Math.Abs(value.Z) > limit))
            throw new InvalidDataException($"{description} exceeds CPM's ±{limit} model-coordinate range.");
    }

    private static void ValidateScale(Vector3 value, string description)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
            throw new InvalidDataException($"{description} must contain finite values.");
    }

    private static bool IsZero(Vector3 value)
        => Math.Abs(value.X) < 0.001f && Math.Abs(value.Y) < 0.001f && Math.Abs(value.Z) < 0.001f;

    private static bool IsOne(Vector3 value)
        => Math.Abs(value.X - 1f) < 0.001f &&
           Math.Abs(value.Y - 1f) < 0.001f &&
           Math.Abs(value.Z - 1f) < 0.001f;

    private static void ValidateCoordinate(float value, string description)
    {
        if (!float.IsFinite(value) || Math.Abs(value) > CpmCoordinateLimit)
            throw new InvalidDataException($"{description} must be finite and within ±{CpmCoordinateLimit}.");
    }
}
