Monster windup cues - remove rectangular warnings

Removed the charger's and whale's rectangular charge lane and path arrows.
Removed the prism hunter's four target-lock corner brackets. All three elites
and the whale now pulse red on their actual sprite silhouette during skill
windup. Strength and pulse speed rise toward release; the prism hunter also
warns during the gap before its second cut. Release, recovery, cancel, death
and victory restore the original palette. Pause freezes the current pulse.

The warning shader mixes red into RGB and preserves the original sprite
alpha, texture binding, pixel sampling and renderer sorting. Passive marine
creatures keep their original material. The shader is in Resources so it is
included in builds. No original sprite or shared art material was modified.

Crab circles, wave escape gaps, mouth vortex, prism cross rays, attack water
effects, damage, collision, range, cooldowns and AI timing stay as before.

Verification: 57 enemy visual/runtime checks and 37 prism combat checks
passed, including actual rendered red-pixel and transparency comparisons.
Six Unity-rendered animation sequences are in frames/, at 800x450 and 24 fps.
effects-overview.png shows eight stages. export-animations.py exports GIFs
without resizing or dithering. The v02 previews remain at their original paths.

Implementation: RegrowthEnemyVisual.cs, RegrowthEnemySkillVfx.cs and
Assets/Resources/RegrowthEnemyWarning.shader. Existing editor validations
now expect sprite-based anticipation and the hostile-only windup material.
Previous affected scripts are under before/. For rollback, merge only this
iteration's changes and remove its new shader; preserve subsequent edits.
