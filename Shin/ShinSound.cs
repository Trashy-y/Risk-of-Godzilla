using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using RoR2;
using UnityEngine;

namespace Riftmaw.Shin;

// His own sounds, made by tools/make_shin_sounds.py. They sit in a sound bank the game's audio engine reads like any of its own,
// so the volume sliders, distance and ducking all apply to them.
internal static class ShinSound
{
    private static bool loaded;

    internal static void Load()
    {
        if (loaded || !AkSoundEngine.IsInitialized()) return;
        loaded = true;
        try
        {
            using var file = typeof(ShinSound).Assembly.GetManifestResourceStream("Riftmaw.Shin.Sounds.bytes");
            using var unpack = new GZipStream(file, CompressionMode.Decompress);
            using var bank = new MemoryStream();
            unpack.CopyTo(bank);
            var pin = GCHandle.Alloc(bank.GetBuffer(), GCHandleType.Pinned);
            // The engine keeps its own copy, so the pin only has to last for the call.
            var result = AkSoundEngine.LoadBankMemoryCopy(pin.AddrOfPinnedObject(), (uint)bank.Length, out _);
            pin.Free();
            if (result != AKRESULT.AK_Success) Debug.LogWarning("Riftmaw: Shin Godzilla's sounds did not load: " + result);
        }
        catch (Exception problem)
        {
            Debug.LogWarning("Riftmaw: Shin Godzilla's sounds did not load: " + problem.Message);
        }
    }

    internal static uint Play(string name, GameObject from) => Util.PlaySound("Play_shin_" + name, from);

    internal static void Stop(ref uint playing, int fade = 250)
    {
        if (playing != 0u) AkSoundEngine.StopPlayingID(playing, fade);
        playing = 0u;
    }
}
