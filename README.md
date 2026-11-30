# Godzilla

Godzilla is a close-range kaiju survivor for the Steam version of Risk of Rain 2. Build Reactor Heat in melee, then spend it on a longer Atomic Breath.

| Slot | Move | How it plays |
| --- | --- | --- |
| Passive | Reactor Heat | Claw, tail, and stomp hits fill the meter. Heat starts draining after five seconds without a hit that generates it. |
| Primary | Rending Claws | Hold the primary button to swipe left, swipe right, then bite. The bite generates more Heat. |
| Secondary | Tail Sweep | Sweep the flanks and rear with the full length of the tail. The more enemies caught, the more Heat you gain, up to five targets. |
| Utility | Seismic Stomp | Lunge in your movement direction and stun enemies on impact. Use it in midair to dive to the ground. |
| Utility alternate | Flying Dropkick | Launch feet-first and stun enemies on impact or landing for 640% damage. Build Heat on hit. 9-second cooldown. |
| Special | Atomic Breath | Aim a piercing beam for 112% damage per tick below full Heat. At 100% Heat, Godzilla fires upward for 3.8 seconds and pulses for 170% damage within 16 meters. Firing empties the meter. |
| Special alternate | Atomic Blast | Fire a short shot that detonates on impact for 900% to 1600% damage. At 100% Heat, the impact deals 2050% and raises a mushroom cloud with a 43-meter knockback wave. 14-second cooldown. |

## Version 0.28.0

Godzilla starts with 240 health, 15 armor, 15 damage, and 4.9 m/s movement speed. He gains 54 health and 3 damage per level. The higher base damage strengthens melee, and the specials use lower damage coefficients to keep beam damage in line and bring down the full-Heat blast's burst.

## Version 0.27.0

Select Godzilla 2024 Evolved in the Loadout tab. The skin has a narrower waist, swept-back pink dorsal spines, and magenta effects for aimed and skyward Atomic Breath and the alternate Atomic Blast.

## Version 0.26.0

Select Godzilla 2019 in the Loadout tab for darker slate scales, larger serrated dorsal plates, a saturated blue Atomic Breath, and a blue Atomic Blast. The default Godzilla 2014 still has a white flame core and now has a bluer edge glow.

## Version 0.25.0

Aimed Atomic Breath has a white-hot core, pale blue edges, and a brighter white dorsal charge inspired by the 2014 film.

## Version 0.24.0

A fitted lower lip closes against the snout at rest and releases during the bite and breath. Aimed Atomic Breath builds blue light from tail to neck and fires a turbulent stream of blue-white flame with a soft impact plume, inspired by the 2014 film.

## Version 0.23.0

The lower jaw sits behind the upper snout when closed. The third hit of Rending Claws leads with a head lunge and snaps the jaws shut on contact. Revised shoulder, neck, and jaw weights reduce skin stretching during attacks.

## Version 0.22.0

The Godzilla 2014 skin has finer scale relief, darker neck folds, weathered dorsal plates, and more detailed eyes, nostrils, and teeth. Footfalls compress the torso before the neck settles, and the claws, bite, tail sweep, and stomp carry their weight through recovery.

## Version 0.21.0

Atomic Blast produces a short explosion below 100% Heat. Starting the attack at full Heat raises a larger mushroom cloud and sends out a delayed shockwave that pushes each enemy once as it reaches them.

## Version 0.20.0

Flying Dropkick turns the soles forward during flight and rolls the feet back for landing. Atomic Breath fires skyward at full Heat and pulses around Godzilla. Atomic Blast has a brighter flash, a shock dome, more hot debris, and a rising fireball that cools into smoke.

## Version 0.19.0

Select Flying Dropkick and Atomic Blast on the Loadout tab. The dropkick crouches, launches feet-first, and recovers after landing. Atomic Blast charges the dorsal plates before releasing a brief shot, a rising fireball, and expanding pressure rings.

## Version 0.18.0

Godzilla holds his jaw shut when idle, walking, and using his claws, tail, or stomp. He opens up for the bite and Atomic Breath, then returns to the closed pose. The tail retains its position in world space as the body moves and turns, with a slower response at the tip and small dust puffs when it slides along the ground.

## Version 0.17.0

The Godzilla 2014 face has a dedicated texture for the amber eyes, shaded sockets, nostrils, gums, tongue, and weathered teeth. Atomic Breath sends a blue glow from the tail toward the neck, brightens the dorsal ridges when the beam fires, and leaves a brief afterglow.

## Version 0.16.0

Godzilla carries his tail low and extended while walking. The tail follows the terrain and lags behind turns. Tail Sweep draws back on one side, travels through the rear, and follows through on the other side, with the tip moving last. Claw swipes lead from the hips, the bite reaches from the neck, and Seismic Stomp settles deeper into its landing. The 2014 skin has charcoal hide, shaded creases, warmer throat and belly tones, and weathered dorsal plates.

## Version 0.15.1

Godzilla starts with 220 health. Atomic Breath fires for 1.2 to 3.8 seconds depending on Heat.

## Version 0.15.0

The survivor appears as Godzilla and the default skin as Godzilla 2014. Claws, bites, Tail Sweep, Seismic Stomp, and the Atomic Breath charge take longer. Godzilla sets his feet before a strike and shifts his weight back during recovery. Tail Sweep starts at the hips and carries through the length of the tail.

## Version 0.14.0

Riftmaw is 10% taller with the original sculpt proportions. The camera sits farther back, and the rig uses longer strides, slower acceleration and turning, and more weight transfer at stops. Claws, the bite, and Tail Sweep have longer follow-through, with stronger feedback when they connect. Seismic Stomp gathers momentum before landing with dust and two ground waves. Footfalls and attacks use game audio cues timed with contact.

## Version 0.13.0

Arm weights follow the sculpt's actual arm surfaces, with a narrow blend at each shoulder. The chest and flanks no longer follow elbow or shoulder motion. Atomic Breath gathers blue sparks at the mouth and fires a bright plasma core wrapped in moving filaments. Terrain hits throw sparks and expanding rings across the surface.

## Version 0.12.0

Rending Claws now shifts weight into alternating swipes and finishes with a head-led bite and a fast jaw snap. Tail Sweep loads through the hips and planted feet, with a delayed whip and recoil at the tip. Seismic Stomp lifts the lead foot and compresses into the landing before Riftmaw stands back up. Atomic Breath lowers the stance during charge, kicks back on ignition, and eases out of the firing pose. Damage and cooldowns are unchanged.

## Version 0.11.0

Riftmaw uses the original Godzilla_101 STL geometry by venota. All 250,000 triangles retain their original vertex coordinates and winding in the bind pose. The rig is fitted to the sculpt's jaw, asymmetrical feet, and eleven-joint tail. The STL supplies the shape and the mod adds skin and dorsal materials.

The source ZIP includes the credited STL and the importer. Run `node rig-reference-stl.cjs Godzilladdd.stl RiftmawModel.rfm` to regenerate and verify the mesh.

## Version 0.10.0

The face follows the reference sculpt more closely, with a squared nose, recessed eyes, stronger cheekbones, smaller teeth, and a tapered jaw with a visible tongue. The eleven-joint tail reacts to turning, acceleration, and landing. During Tail Sweep the base leads, the hooked tip opens a beat later, and the tail settles through recovery.

## Version 0.9.0

The rebuilt mesh follows the STL reference more closely. It has a shorter muzzle, a sloped neck, fuller lower legs, a hooked tail, and taller dorsal plates. The teeth, eyes, jaw hinge, and mouth origin fit the revised head. The outside of the tail curve opens during Tail Sweep.

## Version 0.8.0

A new Riftmaw mesh is built around its skeleton. The silhouette takes its proportions from the Godzilla_101 reference sculpt. The new body has matching feet, a separate hinged jaw, and a continuous taper through five tail joints. Dorsal plates are separate geometry that still responds to Reactor Heat.

## Version 0.7.0

The right heel follows its ankle independently of the tail. Both legs use joint positions fitted to the sculpt's asymmetrical stance. The chest turns independently of the hips, and the walk uses lower steps, a deeper weight transfer, and a brief camera kick on heavy contact. The stomp holds its impact pose longer and adds a stronger camera kick.

## Version 0.6.0

Feet hold their ground contact through the stride and can step while turning or strafing. The hips shift visibly over the planted legs, the shoulders counter-rotate, and the tail follows changes in direction. The claw, bite, and tail attacks transition from windup through contact into recovery without a neutral pose in the middle.

## Version 0.5.0

Riftmaw has new procedural animation for walking, jumping, claw swipes, the bite, Tail Sweep, Seismic Stomp, and Atomic Breath. The rig bends at the knees, ankles, and elbows, and the tail flexes across five joints. The charcoal hide, ash-brown throat and chest, and weathered dorsal plates use color derived from the sculpt's ridges and recesses. The dorsal plates glow as Heat builds and during Atomic Breath.

## Version 0.4.0

Riftmaw uses the 2014-style Godzilla_101 sculpt by venota. The original STL geometry was optimized and given a custom game rig and materials for the mod. The zoomed-out camera and the slow, hard-hitting moves carry over from the previous build.

Reference sculpt credit: [Godzilla_101 by venota](https://www.thingiverse.com/thing:1632495), licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

## Version 0.3.0

The gameplay camera sits 9.8 units behind Riftmaw and slightly above his shoulder. The model uses higher-resolution geometry for the body, head, jaw, limbs and continuous tail, plus 512-pixel color and normal textures for the scales. The 2014 Godzilla film informed the proportions and silhouette of this fan sculpt.

## Version 0.2.0

Riftmaw has a larger basalt-scaled body, a longer tail, and dorsal fins that glow blue as Heat rises. Movement is slower at 5.25 m/s before sprint or items. The attacks take longer to swing, cover more ground, and hit harder. The stomp and bite get the biggest damage increases.

## Install

1. In Thunderstore Mod Manager, select Risk of Rain 2 and create a playtest profile.
2. Install BepInExPack, RoR2BepInExPack, and R2API_Prefab in that profile. Let the manager install their dependencies.
3. Use **Settings → Import local mod** and select the Godzilla mod ZIP. Disable the older Riftmaw package when updating through the manager. For a manual install, put the DLL in `BepInEx/plugins/Riftmaw/Riftmaw.dll`, replacing the previous version.
4. Start modded, select **Singleplayer**, and choose **Godzilla**. The default skin is **Godzilla 2014**.

Version 0.28.0 was tested in solo play on Steam game build 1.5.1. Select one of three skins and equip the alternate utility and special in the Loadout tab. The [survivor balance comparison](docs/Godzilla-survivor-stat-comparison-v028.csv) covers all 21 vanilla survivors and both Godzilla balance snapshots.

## Build from source

Run `dotnet build Riftmaw.csproj -c Release` with a .NET SDK. The project has defaults for the original development machine. Set `GameManagedDir` to the game's `Risk of Rain 2_Data/Managed` directory, `ModProfileDir` to a working profile's `BepInEx` directory, and `PrefabApiDll` to that profile's `R2API.Prefab.dll` if its layout differs. Pass overrides as MSBuild properties, for example `-p:GameManagedDir="C:\Games\Risk of Rain 2\Risk of Rain 2_Data\Managed"`.

