Bilingual game UI

New installations start in English. Change the language on the main menu,
in Options, in the ESC pause menu, in the TAB archive, or in the skill guide.
The language preference is saved immediately as Regrowth.Language.

Translations cover player bars, all ten skills and severed-arm descriptions,
enemy names and states, archive, guide, pause, upgrades, results and legacy
scene text. Supplied card and menu images retain their original files;
Chinese labels are drawn over their existing label regions at runtime.
Previously removed HUD hints and notifications stay hidden.

Edit Assets/Resources/RegrowthLocalization/Strings.json to maintain text.
Ability IDs, AI states, progress and cooldown ownership are language-independent.

Verification: 527 bilingual runtime and text-layout checks passed; 53 skill
acquisition checks and 55 health-bar checks passed. Twenty actual Unity
screenshots show both languages, including the longest skill descriptions.

Original runtime scripts are retained under before/. Rollback should merge
only localization changes if subsequent edits were made in another chat.
The editor verification commands also have localization references that must
be removed if the localization runtime is removed entirely.
