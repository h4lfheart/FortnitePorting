global using static FortnitePorting.Application.AppServices;
global using FortnitePorting.CUE4Parse.Extensions;
global using FortnitePorting.Extensions;
global using FortnitePorting.Shared.Extensions;

using System.Reflection;
using Avalonia.Platform.Storage;
using CUE4Parse.UE4.Objects.Core.Misc;
using FortnitePorting.Models;

namespace FortnitePorting;

public static class Globals
{
    public static readonly FPVersion Version = new(
        Assembly.GetEntryAssembly()!
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion
            .Split('+')[0]);

    public static string VersionString => Version.GetDisplayString();
    public static string VersionLabel { get; } = Version.Identifier switch
    {
        "dev" => "dev-build",
        { Length: 7 } hash when IsCommitSha(hash) => hash,
        _ => VersionString
    };
    public static bool IsDevBuild => !string.IsNullOrEmpty(Version.Identifier);
    public const string ApplicationTag = "FortnitePorting";
    
    public static readonly FilePickerFileType MappingsFileType = new("Unreal Mappings") { Patterns = [ "*.usmap" ] };
    public static readonly FilePickerFileType JSONFileType = new("JSON") { Patterns = [ "*.json" ] };
    
    public static readonly FilePickerFileType MP3FileType = new("MP3 Audio") { Patterns = [ "*.mp3" ] };
    public static readonly FilePickerFileType WAVFileType = new("WAV Audio") { Patterns = [ "*.wav" ] };
    public static readonly FilePickerFileType OGGFileType = new("OGG Audio") { Patterns = [ "*.ogg" ] };
    public static readonly FilePickerFileType FLACFileType = new("FLAC Audio") { Patterns = [ "*.flac" ] };
    
    public static readonly FilePickerFileType ImageFileType = new("Image") { Patterns = [ "*.png", "*.jpg", "*.jpeg", "*.tga" ] };
    public static readonly FilePickerFileType PNGFileType = new("PNG Image") { Patterns = [ "*.png" ] };
    public static readonly FilePickerFileType GIFFileType = new("GIF Image") { Patterns = [ "*.gif" ] };
    
    public static readonly FilePickerFileType PlaylistFileType = new("Fortnite Porting Playlist") { Patterns = [ "*.fp.playlist" ] };
    public static readonly FilePickerFileType ChatAttachmentFileType = new("Image") { Patterns = [ "*.png", "*.jpg", "*.jpeg" ] };
    public static readonly FilePickerFileType BlenderFileType = new("Blender") { Patterns = ["blender.exe"] };
    public static readonly FilePickerFileType UnrealProjectFileType = new("Unreal Project") { Patterns = ["*.uproject"] };
    
    public static readonly FGuid ZERO_GUID = new();
    public const string ZERO_CHAR = "0x0000000000000000000000000000000000000000000000000000000000000000";
    
    public const string DISCORD_URL = "https://discord.gg/FortnitePorting";
    public const string TWITTER_URL = "https://twitter.com/FortnitePorting";
    public const string GITHUB_URL = "https://github.com/h4lfheart/FortnitePorting";
    public const string KOFI_URL = "https://ko-fi.com/h4lfheart";
    public const string WEBSITE_URL = "https://fortniteporting.app";
    public const string DOCS_URL = "https://docs.fortniteporting.app";

    private static bool IsCommitSha(string value)
    {
        foreach (var character in value)
        {
            if (!char.IsAsciiHexDigit(character))
                return false;
        }

        return true;
    }
}