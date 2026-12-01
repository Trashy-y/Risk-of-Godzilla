# Risk of Godzilla

Play as Godzilla in **Risk of Rain 2**. Land claw, bite, tail, and stomp hits to build Reactor Heat, then spend it on Atomic Breath. Choose the charcoal 2014 skin, the blue-finned 2019 skin, or the pink 2024 Evolved skin in the Loadout tab.

![Godzilla 2014 firing Atomic Breath in a solo run](docs/atomic-breath.jpg)

## Install and play

1. Download the [Godzilla 0.29.2 mod ZIP](https://github.com/Trashy-y/Risk-of-Godzilla/raw/refs/heads/main/builds/Godzilla-0.29.2.zip).
2. Open your Risk of Rain 2 profile in Thunderstore Mod Manager. Install **BepInExPack**, **RoR2BepInExPack**, and **R2API_Prefab** with their dependencies.
3. Choose **Settings → Import local mod** and select the ZIP. If you previously installed Riftmaw, disable that copy.
4. Choose **Start modded → Singleplayer → Godzilla**. Open **Loadout** to switch skins or equip Flying Dropkick and Atomic Blast.

## Abilities

| Slot | Move | How it plays |
| --- | --- | --- |
| Passive | Reactor Heat | Claw, tail, and utility hits fill the meter. Save your Heat for an atomic special. |
| Primary | Rending Claws | Hold the primary button to swipe left, swipe right, then bite. Aim up to reach low-flying enemies with the bite. The bite generates more Heat. |
| Secondary | Tail Sweep | Sweep the flanks and rear with the full length of the tail. The more enemies caught, the more Heat you gain, up to five targets. |
| Utility | Seismic Stomp | Lunge in your movement direction and stun enemies on impact. Use it in midair to dive to the ground. |
| Utility alternate | Flying Dropkick | Launch feet-first and stun enemies on impact or landing for 640% damage. Build Heat on hit. 9-second cooldown. |
| Special | Atomic Breath | Tap for a brief aimed shot that preserves Heat (5.5-second cooldown). Hold for the full piercing beam (10-second cooldown). You can move at 30% speed while firing the held aimed beam. At 100% Heat, aim at least 20° upward to keep it aimed, or aim lower for a skyward blast that pulses within 18 meters. |
| Special alternate | Atomic Blast | Fire a short shot that detonates on impact for 900% to 1600% damage. At 100% Heat, the impact deals 2050% and raises a mushroom cloud with a 43-meter knockback wave. 14-second cooldown. |

## Build from source

From the repository root, run:

~~~powershell
dotnet build Riftmaw.csproj -c Release
~~~

The build produces `bin/Release/netstandard2.1/Riftmaw.dll`. Copy it into `BepInEx/plugins/Riftmaw/` in your mod profile. To use a different game or profile location, pass these MSBuild properties:

| Property | Directory or file |
| --- | --- |
| `GameManagedDir` | The game's `Risk of Rain 2_Data/Managed` directory |
| `ModProfileDir` | Your profile's `BepInEx` directory |
| `PrefabApiDll` | The path to `R2API.Prefab.dll` if your profile uses a different plugin layout |

## Credits and project history

The model uses venota's [Godzilla_101 sculpt](https://www.thingiverse.com/thing:1632495), licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The mod adapts the sculpt with a custom rig, animations, textures, and skin variants.

[Changelog](CHANGELOG.md) · [Survivor balance comparison](docs/Godzilla-survivor-stat-comparison-v028.csv) · [Archived hotfix](archive/README.md)
