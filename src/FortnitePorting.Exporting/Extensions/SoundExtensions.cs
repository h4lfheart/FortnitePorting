using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CUE4Parse_Conversion.Sounds;
using CUE4Parse.GameTypes.FN.Assets.Exports.Sound;
using CUE4Parse.UE4.Assets.Exports.Sound;
using CUE4Parse.UE4.Assets.Exports.Sound.Node;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse.Utils;
using FortnitePorting.CUE4Parse.Extensions;
using FortnitePorting.Shared.Extensions;
using Log = Serilog.Log;

namespace FortnitePorting.Exporting.Extensions;

public static class SoundExtensions
{
    private const int DecoderTimeout = 30000;
    
    public static bool TrySaveSoundToPath(USoundWave soundWave, string path,
        FileInfo? binkaDecoder = null, FileInfo? radaDecoder = null, FileInfo? vgmStream = null)
    {
        soundWave.Decode(true, out var format, out var data);
        if (data is null) soundWave.Decode(false, out format, out data);
        if (data is null) return false;

        switch (format.ToLower())
        {
            case "adpcm":
                SaveADPCMAsWav(data, path, vgmStream);
                break;
            case "binka":
                SaveBinkaAsWav(data, path, binkaDecoder);
                break;
            case "rada":
                SaveRadaAsWav(data, path, radaDecoder);
                break;
        }

        return true;
    }

    public static bool TrySaveSoundToPath(USoundWave soundWave, string path, out Stream stream,
        FileInfo? binkaDecoder = null, FileInfo? radaDecoder = null, FileInfo? vgmStream = null)
    {
        if (File.Exists(path) || TrySaveSoundToPath(soundWave, path, binkaDecoder, radaDecoder, vgmStream))
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read);
            return true;
        }

        stream = null;
        return false;
    }

    public static bool TrySaveSoundToAssets(USoundWave soundWave, string assetsRoot, out string path,
        FileInfo? binkaDecoder = null, FileInfo? radaDecoder = null, FileInfo? vgmStream = null)
    {
        path = Path.Combine(assetsRoot, soundWave.GetCleanedExportPath() + ".wav");
        Directory.CreateDirectory(path.SubstringBeforeLast("/"));

        if (File.Exists(path) || TrySaveSoundToPath(soundWave, path, binkaDecoder, radaDecoder, vgmStream))
        {
            return true;
        }

        return false;
    }

    public static bool TrySaveSoundToAssets(USoundWave soundWave, string assetsRoot, out Stream stream,
        FileInfo? binkaDecoder = null, FileInfo? radaDecoder = null, FileInfo? vgmStream = null)
    {
        var path = Path.Combine(assetsRoot, soundWave.GetCleanedExportPath() + ".wav");
        Directory.CreateDirectory(path.SubstringBeforeLast("/"));

        if (File.Exists(path) || TrySaveSoundToPath(soundWave, path, binkaDecoder, radaDecoder, vgmStream))
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read);
            return true;
        }

        stream = null;
        return false;
    }

    private static void RunDecoderProcess(byte[] data, string outPath, string extension, FileInfo? decoder, string argumentsFormat)
    {
        if (decoder is null) return;
        var tempPath = Path.ChangeExtension(outPath, extension);
        File.WriteAllBytes(tempPath, data);

        using (var process = new Process())
        {
            process.StartInfo = new ProcessStartInfo
            {
                FileName = decoder.FullName,
                Arguments = string.Format(argumentsFormat, tempPath, outPath),
                UseShellExecute = false,
                CreateNoWindow = true
            };

            process.Start();
            
            if (!process.WaitForExit(DecoderTimeout))
                process.Kill(entireProcessTree: true);
        }

        FileSystemExtensions.TryDeleteFile(tempPath);
    }

    public static void SaveBinkaAsWav(byte[] data, string outPath, FileInfo? binkaDecoder = null)
        => RunDecoderProcess(data, outPath, "binka", binkaDecoder, "-i \"{0}\" -o \"{1}\"");

    public static void SaveRadaAsWav(byte[] data, string outPath, FileInfo? radaDecoder = null)
        => RunDecoderProcess(data, outPath, "rada", radaDecoder, "-i \"{0}\" -o \"{1}\"");

    public static void SaveADPCMAsWav(byte[] data, string outPath, FileInfo? vgmStream = null)
        => RunDecoderProcess(data, outPath, "adpcm", vgmStream, "-o \"{1}\" \"{0}\"");

    extension(USoundCue root)
    {
        public List<Sound> HandleSoundTree(float offsetTime = 0.0f)
        {
            return root.FirstNode is null ? [] : HandleSoundTree(root.FirstNode.Load<USoundNode>(), offsetTime);
        }
    }

    extension(USoundNode? node)
    {
        public List<Sound> HandleSoundTree(float offsetTime = 0.0f)
        {
            var sounds = new List<Sound>();
            switch (node)
            {
                case USoundNodeWavePlayer player:
                {
                    sounds.Add(CreateSound(player, offsetTime));
                    break;
                }
                case USoundNodeDelay delay:
                {
                    foreach (var nodeObject in delay.ChildNodes) sounds.AddRange(HandleSoundTree(nodeObject.Load<USoundNode>(), offsetTime + delay.GetOrDefault("DelayMin", delay.GetOrDefault<float>("DelayMax"))));

                    break;
                }
                case USoundNodeRandom random:
                {
                    var index = Random.Shared.Next(0, random.ChildNodes.Length);
                    sounds.AddRange(HandleSoundTree(random.ChildNodes[index].Load<USoundNode>(), offsetTime));
                    break;
                }

                case UFortSoundNodeLicensedContentSwitcher switcher:
                {
                    sounds.AddRange(HandleSoundTree(switcher.ChildNodes.Last().Load<USoundNode>(), offsetTime));
                    break;
                }
                case USoundNodeDialoguePlayer dialoguePlayer:
                {
                    var dialogueWaveParameter = dialoguePlayer.Get<FStructFallback>("DialogueWaveParameter");
                    var dialogueWave = dialogueWaveParameter.Get<UDialogueWave>("DialogueWave");
                    var contextMappings = dialogueWave.Get<FStructFallback[]>("ContextMappings");
                    var soundWave = contextMappings.First().Get<FPackageIndex>("SoundWave");
                    sounds.Add(CreateSound(soundWave));
                    break;
                }
                case not null:
                {
                    foreach (var nodeObject in node.ChildNodes) sounds.AddRange(HandleSoundTree(nodeObject.Load<USoundNode>(), offsetTime));

                    break;
                }
            }

            return sounds;
        }
    }


    public static Sound CreateSound(USoundNodeWavePlayer player, float timeOffset = 0)
    {
        return new Sound(player.SoundWave, timeOffset, player.GetOrDefault("bLooping", false));
    }

    public static Sound CreateSound(FPackageIndex soundWave, float timeOffset = 0)
    {
        return new Sound(soundWave, timeOffset, false);
    }
}

public class Sound
{
    public FPackageIndex SoundWave;
    public float Time;
    public bool Loop;

    public Sound(FPackageIndex soundWave, float time, bool loop)
    {
        SoundWave = soundWave;
        Time = time;
        Loop = loop;
    }
}
