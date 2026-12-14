# SOL — First-Person Directional Sword Combat Prototype

Unity 6.3 (6000.3.3f1) · URP 17.3 · Input System 1.17 · C#

A 1v0 training arena for testing directional melee combat: 5 attack directions × 3 intensities = 15 attacks,
procedurally animated, with swept blade collision against a stationary training dummy.

## Getting started

1. Open the project in Unity 6000.3.3f1.
2. Run **SOL ▸ Build Training Arena** (imports TextMeshPro essentials if needed, generates materials, the 15 attack
   assets, prefabs and `Assets/Scenes/TrainingArena.unity`).
3. Press **Play** and click inside the Game view.

Other menu items:

| Menu | What it does |
|------|--------------|
| SOL ▸ Repair References | Reloads all assets by path and re-links the Player prefab and scene. Run this if something says "not assigned". |
| SOL ▸ Run Attack Verification | Simulates all 15 attacks against the dummy (several frame rates and distances) and prints a report. |
| SOL ▸ Regenerate Attack Data | Resets the 15 attack assets to the default poses, timings and damage. |

Command-line build + verification (Unity must be closed; exits with 0 pass, 1 exception, 2 TMP missing, 3 verification failed):

```
Unity.exe -batchmode -nographics -projectPath <path> -executeMethod Sol.EditorTools.SolPrototypeSetup.BuildAndVerifyBatch -logFile build.log
```

## Controls

| Action | Controller | Keyboard / Mouse |
|--------|-----------|------------------|
| Move | Left stick | WASD |
| Look | Right stick | Mouse |
| Normal attack | X | Left mouse button |
| Light attack | Y | Left Ctrl |
| Heavy attack | B | Left Shift |
| Upper / Lower / Left / Right attack | Hold D-pad Up / Down / Left / Right while attacking | Hold Arrow keys |
| Toggle debug panel | View | F1 |
| Release mouse cursor | | Esc (click to recapture) |

No direction held = forward thrust. RT is currently unbound. Turning off **Intensity Buttons Attack** on
`PlayerInputHandler` switches to the original scheme (hold Y/B as modifiers while pulling the attack action;
bind RT to the `AttackTrigger` action in `Assets/Input/SolControls.inputactions` for that).

### Input rules
- One press = one attack. No repeats while held, no queueing, no cancelling.
- Direction and intensity are locked when the attack starts; releasing buttons mid-attack changes nothing.
- Conflicting directions: the most recently pressed one wins.
- Grace period (`modifierGracePeriod`, 60 ms): a D-pad direction pressed just after the attack button still applies,
  as long as the attack is still winding up. The wind-up restarts from the sword's current pose.

## Configuration

- **Attacks**: `Assets/ScriptableObjects/Attacks/Attack_<Intensity>_<Direction>.asset`. Each has damage, wind-up /
  active / recovery durations, poses (wind-up, strike path, strike end, recovery, optional rest override),
  interpolation mode and animation curves. Select the Player's `SwordRig` and set **Preview Attack** on `SwordAnimator`
  to draw an attack's grip (yellow) and tip (red) path in the Scene view.
- **Player** (`Assets/Prefabs/Player.prefab`): `PlayerMovement` (speed, acceleration, deceleration, gravity),
  `PlayerLook` (FOV, stick speeds, response curve, look acceleration, mouse sensitivity), `PlayerInputHandler`
  (dead zones, thresholds, grace period), `SwordRigAim` (how much of the camera pitch attacks follow: 100% idle, 50% attacking).
- **Hit detection** (`SwordHitDetection` on the sword): blade samples, cast radius, max tip travel / angle per sub-step,
  gizmos (enable Gizmos in the Game view to see swept blade positions and contact points).
- **Dummy**: flash colour/duration, hit log (also shown at the bottom of the debug panel).
- **Damage numbers**: colours per intensity on `DamageNumbers` in the scene (Light white, Normal yellow, Heavy red).

## Architecture

```
Scripts/Player    PlayerInputHandler → PlayerMovement, PlayerLook, CombatController (input only issues requests)
                  SwordRigAim, FirstPersonArm
Scripts/Combat    CombatController   Idle → WindUp → Active → Recovery state machine; applies damage once per target
                  ISwordMotion / SwordAnimator   procedural animation (replaceable by authored animation or IK)
                  SwordHitDetection  swept sphere casts along the blade between frames (position lerp + rotation slerp)
                  AttackData, AttackLibrary, DamageInfo, IDamageable, IHitbox, DamageEvents
Scripts/Training  TrainingDummy (infinite health, IDamageable), DummyHitbox (region collider), BodyRegion
Scripts/UI        DamageNumber, DamageNumberSpawner (listens to DamageEvents), CombatDebugUI
Editor            SolPrototypeSetup, AttackPresets, SolAttackVerifier
```

`CombatController.TryStartAttack(direction, intensity)` is input-agnostic, so an AI can drive the same system later.
