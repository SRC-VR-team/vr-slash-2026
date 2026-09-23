# Laser module gameplay verification

Open `LaserModuleGameplayTest.unity` and enter Play Mode. The scene starts the production `GameManager` path. Press `U` to install `Laser.asset` through `GameManager.RequestUpgrade`; fire using the normal PlayerInput left-click path.

## 20m range cases

The muzzle-aligned range rig places the targets at these forward distances (target center from muzzle):

| Target | Distance | Expected result with Laser | Purpose |
| --- | ---: | --- | --- |
| Target 2 | 12m | Hit | Beyond the default weapon's 10m range, but within Laser's 20m range |
| Target 3 | 18m | Hit | Inside Laser's 20m range |
| Target 4 | 22m | No hit | Outside Laser's 20m range |

For an unambiguous range result, deactivate the other targets in the Hierarchy before firing; the `T` key toggles all targets together. The on-screen controller and `F9` snapshot retain target hit/HP counts. Use `R` to reset target state and `A` to realign the range rig to the muzzle.

## Existing gameplay checks

- Target 1 has two overlapping colliders and verifies one `IDamageable` target is damaged once per shot.
- The current line has only three targets inside 20m; Target 4 is outside range. It cannot independently verify the three-target piercing cap. That check needs a fourth distinct target placed inside 20m while keeping the separate 22m range case.
- The production GameManager, PlayerRig, UpgradeData, and RequestUpgrade installation path remains in use; the scene controller only provides test keys and status display.
