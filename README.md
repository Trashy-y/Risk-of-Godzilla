# Risk of Godzilla

Play as Godzilla in **Risk of Rain 2**. Land claw, bite, tail, and stomp hits to build Reactor Heat, then spend it on Atomic Breath. Choose the charcoal 2014 skin, the blue-finned 2019 skin, or the pink 2024 Evolved skin in the Loadout tab.

![Godzilla 2014 firing Atomic Breath in a solo run](docs/atomic-breath.jpg)

## Install and play

1. Download the [Godzilla 0.32.0 mod ZIP](https://github.com/Trashy-y/Risk-of-Godzilla/raw/refs/heads/main/builds/Godzilla-0.32.0.zip).
2. Open your Risk of Rain 2 profile in Thunderstore Mod Manager. Install **BepInExPack**, **RoR2BepInExPack**, and **R2API_Prefab** with their dependencies.
3. Choose **Settings → Import local mod** and select the ZIP. If you previously installed Riftmaw, disable that copy.
4. Choose **Start modded → Singleplayer → Godzilla**. Open **Loadout** to switch skins or equip Flying Dropkick and Atomic Blast.

## Abilities

| Slot | Move | How it plays |
| --- | --- | --- |
| Passive | Reactor Heat | Claw, tail, and utility hits fill the meter. Save your Heat for an atomic special. |
| Primary | Rending Claws | Hold the primary button to rake left and right for 205% each, then lunge in and bite for 390% and extra Heat. Aim up to bite low-flying enemies. |
| Secondary | Tail Sweep | Spin a full circle and whip the tail through everything around you for 425% damage and heavy knockback. Each enemy hit adds Heat, up to five. 5-second cooldown. |
| Utility | Seismic Stomp | Rear up and stomp forward, stunning enemies with a 560% shockwave that also reaches low fliers. Use it in midair to dive down and stomp on landing. 8-second cooldown. |
| Utility alternate | Flying Dropkick | Sail feet-first a long way and stun enemies on impact or landing for 640% damage, rebounding off what you hit. Build Heat on hit. 9-second cooldown. |
| Special | Atomic Breath | Tap for a brief aimed shot that preserves Heat (5.5-second cooldown). Hold for the full piercing beam, 95% to 125% per tick by Heat (10-second cooldown). You can move at 30% speed while firing the held aimed beam. At 100% Heat, aim at least 20° upward to keep it aimed, or aim lower for a skyward beam that pulses for 340% within 18 meters. |
| Special alternate | Atomic Blast | Tap for the same quick aimed shot as Atomic Breath, which preserves Heat and can pick off fliers (5.5-second cooldown). Hold to fire a short shot that detonates on impact for 900% to 1600% damage. You are invulnerable during the 0.43-second beam. At 100% Heat, protection begins 0.6 seconds before firing and the impact deals 2050% within 18 meters and raises a mushroom cloud with a 43-meter knockback wave. 14-second cooldown. |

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

### Solo mutation preview

Set `MutationPreview = true` under `[Playtest]` in `BepInEx/config/com.riftmaw.survivor.cfg` and restart. This optional HUD works with any solo survivor. It tracks progression and selections only. It does not change your model, skills or stats.

Earn 1 point for a normal kill, 4 for an elite or 20 for a boss. Enemy damage worth 10% of combined maximum health earns 2 points. Charging a teleporter earns 25. At 100 points, press F5 and pick with F2, F3 or F4 to advance from Form 2 to Form 3. Earn another 150 to reach Form 4. Later teleporters offer additional adaptations up to four total. Progress resets each run.
