using System;
using System.IO;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using OpenRA;
using OpenRA.Support;

var expectedChannels = int.Parse(args[1]);
var expectedFrames = int.Parse(args[2]);
using var input = File.OpenRead(args[0]);
var common = new AssemblyLoader(args[4]).LoadDefaultAssembly();
var loaderType = common.GetType("OpenRA.Mods.Common.AudioLoaders.Mp3Loader", throwOnError: true);
var loader = (ISoundLoader)Activator.CreateInstance(loaderType);
if (!loader.TryParseSound(input, out var sound))
    throw new InvalidDataException("OpenRA's MP3 loader rejected the fixture");

using var format = sound;
using var pcm = format.GetPCMInputStream();
var assembly = pcm.GetType().Assembly;
var context = AssemblyLoadContext.GetLoadContext(assembly);
var resolvedByOpenRa = context != AssemblyLoadContext.Default && context == AssemblyLoadContext.GetLoadContext(common);
var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(assembly.Location)));
using var samples = new MemoryStream();
pcm.CopyTo(samples);
var bytes = samples.ToArray();
var frames = bytes.Length / (2 * format.Channels);
Console.WriteLine(JsonSerializer.Serialize(new
{
    path = assembly.Location,
    assemblyVersion = assembly.GetName().Version.ToString(),
    mvid = assembly.ManifestModule.ModuleVersionId,
    sha256 = hash,
    loaderPath = loader.GetType().Assembly.Location,
    resolvedByOpenRa,
    streamType = pcm.GetType().FullName,
    channels = format.Channels,
    sampleRate = format.SampleRate,
    sampleBits = format.SampleBits,
    pcmBytes = bytes.Length,
    pcmFrames = frames,
    pcmSha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
}));

if (hash != args[3])
{
    Console.Error.WriteLine("MP3Sharp assembly identity mismatch");
    return 2;
}

if (!resolvedByOpenRa || pcm.GetType().FullName != "MP3Sharp.MP3Stream" || format.Channels != expectedChannels
    || format.SampleRate != 44100 || format.SampleBits != 16
    || bytes.Length != expectedFrames * expectedChannels * 2
    || Array.TrueForAll(bytes, b => b == 0))
    throw new InvalidDataException("Unexpected PCM returned by OpenRA");

return 0;
