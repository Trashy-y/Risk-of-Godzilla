using RoR2;

namespace Riftmaw;

// His roar and last cry belong to the Alloy Hunter, whose sound bank the game only loads when that boss appears.
// Loading it through the game's own bank manager shares its use count, so the boss's own load and unload still work.
internal static class GodzillaVoice
{
    internal const string Roar = "Play_alloyHunter_VO_short_loud", LastCry = "Play_alloyHunter_VO_death";
    private const string Bank = "DLC3_Boss_AlloyHunter";
    private static bool loaded;

    internal static void Prepare()
    {
        Load();
        // The audio engine may not be running yet while content loads.
        RoR2Application.onLoad = (System.Action)System.Delegate.Combine(RoR2Application.onLoad, new System.Action(Load));
    }

    private static void Load()
    {
        if (loaded || !AkSoundEngine.IsInitialized()) return;
        loaded = true;
        AkBankManager.LoadBank(Bank, false, false);
    }
}
