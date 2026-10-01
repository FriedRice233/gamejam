Enemy skill effects - v0.9 document

The three elite types and whale boss keep their existing AI, damage,
movement, cooldowns, collision, sprites and attack ranges. Added effects
render snapped pixel geometry; they contain no damage colliders or random
draws. Every phase follows the existing combat state, including pause,
windup, release, recovery, death and victory.

Charger: red straight warning, nose charging accents, a rear water wake,
collision splash, and rotating yellow stun stars.
Abyssal crab: an amber three-unit area, closing countdown ring, a detached
three-unit slam shockwave, pale water spray and sandy debris.
Prism hunter: fixed target brackets, the original two diagonal warning
rays, magenta then cyan sparks on their separate release beats, and light
fragments during its existing 1.4-second recovery. Walls still clip the rays.
Whale tidal wave: white foam crests replace bubble styling; the original
18 projectiles, three fixed escape gaps, 0.38-unit collider, speed and
edge destruction remain unchanged.
Whale abyssal maw: a black vortex at the actual mouth, five inward spiral
water strands and the existing nine-unit radius guidance.
Whale charge: the original windup and seven-unit-per-second movement,
a conical white bow wave, rear water wake and a large terminal splash.
Elite/boss hit feedback: a pale blue splash lasting 0.3 seconds.

Charge warning uses the same whale capsule sweep as its movement, and
the visible lane ends at the terrain surface. Detached impact bursts stay
at the strike location if the attacker moves. Stun stars replace the old
generic yellow flash for enemies that have the authored visual rig.

Validation: 43 enemy VFX checks, 37 original prism attack checks and
99 player skill VFX integration checks passed. See validation.txt,
elite-prism-shark-v01/runtime-validation.txt and skill-vfx-v02/validation.txt.
Six actual Unity sequences: frames/<attack>/frame-*.png, 800x450, 24 fps.
Eight sampled stages: effects-overview.png. GIFs are exported without
resizing or dithering by export-animations.py.

Implementation: Assets/Scripts/Regrowth/RegrowthEnemySkillVfx.cs and
RegrowthEnemyBurstVfx.cs; visual hooks in RegrowthEnemyVisual.cs,
RegrowthPrismShark.cs, RegrowthEnemy.cs and RegrowthSkillEffect.cs.
Editor checks/capture: RegrowthEnemyVfxValidation.cs, verifyEnemyVfx and
captureEnemyVfx in the existing Unity link. The legacy skill VFX check
now enters crab windup before testing its detached release effect.

Original affected runtime sources are in before/. To roll back, merge
only these VFX changes, remove their new runtime components/editor checks
and bridge command references. Preserve any later changes from other chats.
