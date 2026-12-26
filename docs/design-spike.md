# Design spike: articulated towing on Meitou 0.49.1

Date: 2026-12-25. Research only; no mod code. Sources read:

- Meitou v0.49.1: `scratchpad/src/meitou-0.49.1`, especially `docs/modding.md` and `docs/replication.md`.
- VF: the clone at `Meitou-Harness/upstream/VehicleFramework` (HEAD `c2fabd5`, its local tag v0.4.3). Read for its docs and its public
  surface. Internals are named only where a patch or an upstream request would touch them. No code is copied.
- Meitou-Harness, Meitou-Mounts (`src/CartCages.cs`, `DESIGN.md`) and Meitou-Vehicles (`src/Runabout.cs`).
- VF PR #2 and the issue list, through the GitHub API.

Units are VF units (10 cm). The sim runs at 30 ticks a second.

## Summary

- **A VF vehicle is one rigid body.** Each vehicle is a single Bepu body in VF's own deterministic scene. VF uses **no joints at
  all.** Its wheels are sweeps, not bodies.
- **The public API cannot couple two bodies.** A mod can change a vehicle's velocity once a tick (`ShoveVehicle`) or teleport it
  (`PlaceVehicle`). It has no per-substep force hook, no constraint and no contact filter.
- **Recommendation:** make the trailer an ordinary VF ground vehicle with free-rolling wheels. Couple it to the tower with a
  **soft hitch joint** (option b). The joint is applied each physics substep through one Harmony prefix, using the Harness's fail-safe
  patch style. Its wheels then make it track like a real trailer, with off-tracking and jackknifing.
- **Build a public-API probe first** (M0). It uses `ShoveVehicle` once a tick, with no Harmony, and tells us early how far the public
  route goes.
- **In parallel, ask VF upstream for a coupling API** (option d). The patches then become a stopgap.
- **Rejected as the main mechanism:** the kinematic follower (a) clips through statics, and the Harness way (c) needs a phantom
  driver and cannot reverse.

## 1. How VF vehicles do physics

### One body per vehicle

- **The scene is VF's own.** `VehiclePhysics` is a deterministic BepuPhysics scene, separate from the ragdolls' scene, which steps
  in real time. It holds static terrain and building tiles near the vehicles. The engine pins Bepu 2.4.0
  (`Meitou.Simulation.csproj`).
- **Each vehicle is one dynamic body.** The body is a compound of the definition's boxes (`Boxes`), and a ground vehicle's main box
  has chamfered ends. Mass and inertia come from the definition and its load. The only extra bodies are a fallen walker's leg bones.
- **Wheels are not bodies.** Each wheel is a cylinder swept down against the statics and the other vehicles' bodies. The ground
  model applies drive, brake, grip and suspension as impulses at the contact points. This happens in `VehicleDynamics.Step`, which is
  internal, once per vehicle per substep.
- **The step:** `VehicleSystem.SlowWorld` runs once a tick, in this order:
  1. Orders, then combat AI, convoys and columns, then avoidance.
  2. `Prepare` for each vehicle. This sets the driver's input and decides whether the body is held kinematic.
  3. `Steps = 2` substeps. Each one runs every vehicle's dynamics step, then one `Simulation.Timestep`.
  4. Collisions, legs, weapons, shells and blasts.
- **Contacts:** `VehicleContacts` lets a vehicle touch the statics and other vehicles. It does not touch its own ramp plate, nor a
  vehicle it carries on a closed deck (the `VehicleTag.Carrier` rule). Body-to-body contacts damage vehicles (`VehicleCrashes`).
- **Parking:** an unmanned or still vehicle gets `DriveInput.Hold`, which means full brakes (`Braking` defaults to 80). After 60
  still ticks (`ParkTicks`), its body is made kinematic ("held"). A held body ignores impulses.

### Joint, rope and coupling concepts

| Concept | What it is | Use for towing |
|---|---|---|
| `Tether` (anchor chains) | Internal and pure. A semi-hard leash from a point on a body to a **fixed world point**: free within its reach, then a spring that grows in softly with damping and a cap, and it never pushes. `HullDynamics` applies it to hulls only. Its own doc says that a line to another body "would take the equal and opposite pull at its own point". That case is not implemented. | It is the right *idea* for a rope tow (a broken-down vehicle on a rope), and it shows VF's taste in soft constraints. Ropes are for later. |
| `VehicleLoads` (deck carriage) | A vehicle parked on a closed deck is made kinematic. Each step, it is put where the carrier has it, and the pair stops touching. It is let go when the deck opens or the carrier tilts. | It is a working **kinematic follower** inside VF, and it shows the contact exclusion we need. It is rigid, not articulated. |
| Columns and convoys | AI following: each vehicle drives the trail of the one ahead, at a gap that grows with speed. | It is not a coupling. It shows that VF's drivers can follow a trail, and that is all option (c) would get. |
| Runabout rear module (`Lengthened`) | A component that adds two trailing wheels and a box to the **same** body. | This is a rigid tow that works today. It is our zero-risk baseline, but it does not articulate. |

### What a mod can do each tick through the public API

- **Hear about vehicles:** `IVehicleListener` gets `Spawned`, `Removed`, `Boarded`, `Left`, `Damaged`, `Broke`, `Repaired` and
  `Destroyed`. There is **no tick or step event.** Loading a save raises none of them.
- **Read state:** `world.SystemOf<VehicleSystem>().View(world, id)` gives a `VehicleSnapshot` with position, rotation, speed,
  riders, `Goal` and the definition. There is no list of vehicles, so the Harness probes the id numbers upward.
- **Act on vehicles:**
  - `ShoveVehicle(id, velocity) { At }` changes the body's velocity at once. With `At`, it applies an impulse at that point, which
    also turns the body (issue #8). It lets a held body go first.
  - `PlaceVehicle(id, pos, rot) { Velocity }` teleports the body.
  - `VehicleSystem.DriveTo`, `StopVehicle`, `Spawn`, `Remove`, `Seat` and `Unseat` are public.
- **Queue commands from the sim:** `world.Commands.Enqueue(cmd with { Tick = world.Tick })`. The engine does this itself (`ModMaps`,
  `ModTerrain`), and the determinism contract says outside input goes through `Enqueue`. A command queued in `SlowWorld` is applied
  in the next tick's `Inputs`, before VF's step. That is **one tick of lag, once per tick, before both substeps.**
- **So:** a mod can apply one velocity impulse per tick, at a point, through the public API. It cannot apply a force each substep,
  add a constraint, exclude a pair from contact, release brakes on an unmanned vehicle, or stop the parking hold. Each of those
  needs Harmony on internals, or upstream.

### Two facts that shape every option

1. **An unmanned trailer brakes with full force.** Workaround without Harmony: give the trailer's definition `Braking = 0`. It then
   rolls freely but cannot park on a slope by itself (see the risks).
2. **A still trailer turns kinematic after 2 s.** `ShoveVehicle` lets it go. A per-substep joint needs a Harmony prefix on the
   private `VehicleSystem.Hold` that refuses to hold a hitched trailer while its tower is free.

## 2. Hitch options

Probe (`scratchpad/towing-probe/kin.py`): single-track kinematics at the runabout's numbers. The wheelbase is 22.5 and `MaxSteer` is
0.55, so the rear axle's minimum radius is 36.7. The hitch is 8 behind the rear axle, at the tail (z -19).

| Drawbar L (hitch to trailer axle) | Steady articulation at full lock | Trailer axle radius | Off-tracking inside the tower's rear wheels | Reversing straight from 2°: time to 60° |
|---|---|---|---|---|
| 15 | 36° | 34.4 | 2.3 | 1.8 s |
| 20 | 45° | 31.8 | 4.9 | 2.4 s |
| 30 | 65° | 22.6 | 14.1 | 3.5 s |

The numbers show three things:

- **Short drawbars:** a short drawbar (15 to 20) keeps off-tracking under half a metre, so the tower's path nearly covers the
  trailer's.
- **Reversing:** reversing without active steering jackknifes in about 2 s at 3 m/s, whatever the method. A coupling that is
  faithful physically will jackknife.
- **Long towables:** a long towable, such as a mobile base with L of 30 or more, cuts corners by 1.4 m or more. Its paths must
  allow for that.

### (a) Kinematic follower

**How it works:** each tick, the trailer's yaw is advanced by the tractor-trailer equation (the probe's model). It is put at the
hitch, by `PlaceVehicle` or by holding it kinematic as `VehicleLoads` does.

**Pros:**

- Exactly deterministic: pure math on the tower's pose.
- The trailer's pose is already saved by VF, so our state is only the link.
- Can be done with public commands.
- No tuning and no oscillation. Reversing can be clamped as we like.

**Cons:**

- A kinematic body does not collide with statics. With `PlaceVehicle`, the body is dynamic between teleports, so it hits a wall and
  is then put back inside it, which jitters or tunnels.
- The trailer's mass never reaches the tower: no slowdown uphill, and no push when braking.
- Terrain has to be sampled by hand. Placing by command lags one tick, which is 0.8 at 24 m/s, unless the position is extrapolated.
- Characters hit by a teleported body may be handled oddly by VF's impact code.

**Risks:**

- Teleports may look like snaps if the display does not interpolate a `PlaceVehicle`.
- `PlaceVehicle` puts the anchors back and lets the hold go each tick, so it fights VF's own logic.

### (b) Force-based joint between two VF bodies

**How it works:** a hitch point on each body. Each substep, a spring and damper pulls the two points together, the same impulse
applied opposite on each body. There are two ways to apply it:

- **(b1) Our own impulses** from one Harmony prefix on `VehiclePhysics.Step(dt)`. It runs once per substep, after the wheels and
  before the solver.
- **(b2) A native Bepu `BallSocket`** plus a `SwingLimit`, added to VF's `Simulation` by reflection.

M0 is a public-API variant: a `ShoveVehicle` with `At` at each hitch, once a tick.

**Pros:**

- Physical: the tower feels the load. The trailer's own wheels give lateral grip, so off-tracking, sway and jackknifing *emerge*.
- Collisions with statics, characters and other vehicles stay VF's.
- Reversing behaves as a real trailer does.

**Cons:**

- Needs Harmony on internals for anything finer than one impulse a tick (`VehiclePhysics.Step`, `Hold`, `Vehicle.Body`).
- Tuning: a spring stiff enough to hold the hitch, yet stable with 2 substeps of 1/60 s. At about 5 Hz with critical damping,
  ωdt = 0.5, which is stable. The stretch is about 3 mm under a 0.3 g pull on a 500 kg trailer.
- The tower and the trailer must not collide at the hitch.

**Risks:**

- Heavy trailers: at a mass ratio over about 5, an explicit spring wobbles. Move to (b2) for mobile bases.
- (b2) is untested: kinematic-to-kinematic constraints, body removal with a live constraint, and warm-start impulses that are not
  saved.
- If VF teleports one body (recover, deck carriage, `PlaceVehicle`), the joint yanks the other.
- Patches break when VF renames internals. The mitigation is the Harness pattern: fail safe, log "towing off", and unhitch.

### (c) The Harness way

**How it works:** the Harness cart is **one** VF vehicle. The animal is a *rider* in a walking seat, and the harness component gives
the cart's own wheels their watts. A Harmony postfix on `VehicleEngines.Step` refuses drive when the shafts rule fails. Carried over
to vehicles, the trailer would be a self-driving VF vehicle: its route is set to the tower's hitch each tick (`DriveTo`), and its
engine runs only while it is hitched.

**Pros:**

- Every piece is proven in our code: drive gate, seat guard, and rules read from the world each tick.
- Collisions and saves are VF's own.

**Cons:**

- `DriveTo` drives only with a driver character seated, so it needs a phantom crewman.
- The trailer steers its front wheels to chase a point. That is car-following, not articulation: no fixed hitch distance, lag at
  speed, and no load on the tower.
- Reversing as a coupled pair is not possible. Each driver plans its own route.

**Risks:**

- The phantom driver can be shot, can show in the squad, and can trip VF's combat AI and convoy grid.
- Behaviour drifts with each VF driver change.

**Keep from it:**

- The **drive gate**: stop the tower past the jackknife limit, or while it reverses with a heavy trailer.
- The **seat guard**: refuse the trailer's driver seat (VF requires exactly one), and keep caged prisoners out of VF seats.
- The **fail-safe patch style.**

### (d) Upstream coupling API

**How it works:** ask deseven for, for example:

- `Hitch` points on `VehicleDefinition`.
- A `CoupleVehicles(tower, trailer)` / `UncoupleVehicles` command.
- A joint inside VF's scene, saved and hashed.
- Pair contact exclusion, the reuse already used for deck carriage.
- A trailer's brakes following its tower's.
- Parking that holds the train as one.
- Avoidance and convoys that treat the train as one, and path planning that knows the off-tracking.
- A `Coupled` field on `VehicleSnapshot`.

**Pros:**

- It is the right owner: VF's internals stop being our problem.
- It stays deterministic and saved by construction, and survives VF updates.
- Upstream takes small API requests quickly: #8 (`ShoveVehicle.At`) was opened on 12-15 and closed on 12-16. #3, #4, #6 and #7
  are closed too, and #1 ("engine hooks that could replace the remaining patches") is open.

**Cons:**

- The timeline and the final shape are not ours.
- Planning and avoidance for trains are a large ask.

**Risks:**

- It may be declined or reshaped.
- Code written before it lands will be rewritten. Keep our side thin.

### Comparison

| | (a) kinematic | (b) joint | (c) Harness way | (d) upstream |
|---|---|---|---|---|
| Determinism | Exact (pure math) | Yes. VF's scene is deterministic; our impulses run serially in a fixed id order. | Yes | Yes |
| Saves | VF saves both poses; we save the link | The same. A joint's warm start is lost at a load: a small settle, as VF's own contacts have. | The same, plus the phantom driver | VF's |
| Pathfinding, turning circle | The tower plans alone; the trailer cuts corners | The same | Each plans alone; the trailer may take another way | Can be fixed upstream |
| Reversing, jackknife | Whatever we script; no physics | Real: unstable, with a limit and a gate needed | Not coupled | Upstream's |
| Collisions | Broken with statics | VF's own; a pair exclusion is needed | VF's own | VF's own |
| Multiplayer | The sim runs on the server; clients get VF snapshots. Teleports may snap. | The same. Nothing new crosses the wire, except a `Coupled` flag in our own snapshot. | The same | The same |
| Patches needed | None with commands | 1 to 3 Harmony patches | 2 (gate, guard) | None |
| Verdict | No, except as a fallback for kinematic "parked train" moves | **MVP** | Reuse its patterns | **Ask now** |

**Multiplayer:** Meitou multiplayer is server-authoritative replication (`docs/replication.md`), not lockstep. Our system runs only on
the server, and replica clients see two ordinary VF vehicles. Determinism matters for `mod-check`, golden hashes and future replays.
Our link table must therefore be in `IStateHashed`, and no static state may outlive a world.

## 3. What the towables need

| Towable | Built from | Needs |
|---|---|---|
| **Trailer (MVP)** | A VF ground vehicle definition: a box with 2 free wheels (`Driven = false`) and `Braking = 0`. Its tongue is in the mesh, not in `Boxes`, so the boxes keep clear of the tower. It has one dummy driver seat, because VF requires one. Its storage is VF's (`VehicleInventories`). | The seat guard refuses its driver seat. A hitch-ball component, or a built-in hitch point, on the runabout's tail (z about -19, without the rear module). |
| **Mobile prison** | The trailer plus cage places. VF refuses imprisoned characters as riders (`VehicleRiders` requires `IsImprisoned: false`), so cages **cannot be VF seats**. | Port the Mounts design: an engine `Fixture` of kind Cage that we own, answered by a `FixtureRegistry.Find` postfix (`CageRegistryPatch`). The prisoner is held each tick at a cage point in the trailer's space, read from its snapshot pose, and the fixture moves with it. Load and unload orders, saves and the post-load wait come across too. Our code, so it can be shared, but as a **copy or a shared library**, not a dependency on Mounts. Mounts never references VF. Check: VF's deck code must not take a held prisoner as a deck walker. |
| **Turret platform** | VF weapons as they are: `WeaponStationDefinition` with a gunner seat (`WeaponOperator.Seat`), an ammo store, and a gun slot or a built-in gun. The weapons code does not check for a driver. | Nothing new for firing. Check: combat AI on the *tower* does not know the platform; it may manoeuvre in ways that jackknife. Keep the gate on. A gunner in a trailer counts as a rider of the trailer, not of the tower, for convoy and combat choices. |
| **Mobile base** | A long, heavy trailer with a deck: PR #2 (multi-level). PR #2 is still an **open draft** (updated 2026-12-23). It waits on two MeitouClient hooks (world items moving with a vehicle, building footprints) and may change its cutaway hook. It redefines `DeckLevel`. | A mass ratio of 5 to 20 against the tower: use the (b2) native joint or upstream. Off-tracking of 1.4 m or more: the tower's paths need a wider corridor. A closed deck while moving; furniture is usable only when parked (a PR #2 limit). Wait for PR #2 to merge, and design against neither `DeckLevel` shape. Meitou-Vehicles' `vf-vehicle-requirements.md` §8 already plans the carrier for it. |

## 4. Recommendation

### Approach

1. **Option (b1):** our own soft hitch joint on two ordinary VF vehicles, applied per substep from one Harmony prefix. It is guarded
   the Harness way: if a target is missing, log `towing off` once, and the hitch command is greyed and refused.
2. **Reuse the Harness patterns:**
   - The drive gate on the tower, past the articulation limit or while it reverses with a heavy trailer.
   - The seat guard on the trailer's driver seat.
3. **File the upstream request (d)** as soon as M1 shows which internals we touched. That list is the request.
4. **Keep (b2)**, the native Bepu joint, for heavy towables, and the runabout's rigid rear module as the no-risk fallback.

### MVP: one trailer behind the runabout

- **Content:**
  - `mvt-trailer`: a two-wheel box trailer with free wheels, `Braking = 0`, storage, and L = 15 to 20.
  - A hitch point on the runabout without its rear module (with the module, the hitch would be at its tail, z -38).
- **Orders:** "Hitch to <vehicle>" and "Unhitch", from the vehicle menu. Each one queues a `SimCommand`. Hitching works only when the
  two hitch points are within 3 and both vehicles are still.
- **Sim:** a `TowingSystem` (`ITickSystem`, `IStateHashed`, `IModSaveData`) holds the links (tower id, trailer id), ordered by
  trailer id. Each substep: read both bodies, apply the spring and damper at the hitch points, cap the force, and record the
  articulation angle. Do this in a fixed order.
- **Patches:**
  1. A prefix on `VehiclePhysics.Step`: the joint.
  2. A prefix on `VehicleSystem.Hold`: no kinematic hold for a trailer while its tower is free.
  3. A pair contact exclusion: set the trailer body's `VehicleTag.Carrier` to the tower, or keep the boxes clear and accept contact
     only near the jackknife angle.
  4. The drive gate: refuse the tower's drive past 70° articulation, with one message.
- **Out of scope:** reversing by the AI (allowed, but gated at the limit), convoys of trains, ropes, more than one trailer, and NPC
  towing.

### Milestones

| # | What | Done when |
|---|---|---|
| M0 | **Public-API probe, no Harmony.** Spawn a runabout and a `Braking = 0` box trailer headless (Harness `tools/runner` or `tools/fixture`). Each tick, enqueue a `ShoveVehicle` with `At` at both hitches (opposite impulses). | We know the hitch gap and the wobble at 10 and 24 m/s. If they are good enough, the MVP may need no joint patch. `mod-check` passes. |
| M1 | The joint patch, the hold patch and the contact exclusion. Tune the spring. | The trailer follows a scripted figure-eight with a gap under 0.5. The articulation matches the probe table within 10%. `mod-check` passes. |
| M2 | The hitch and unhitch orders, save and load, the state hash, and the "towing off" fallback. | A save and load mid-tow continues. Unhitching leaves a parked trailer. A missing patch target leaves the game playable. |
| M3 | Trailer mesh (kenshi-blender skill), hitch ball on the runabout, gate messages. In-game checklist. | Plays in Meitou. |
| M4 | Upstream request filed, with the M1 list of internals and the probe numbers. | Issue open. |
| M5 | Turret platform: VF stations on a trailer. | A gunner fires from a towed platform under way. |
| M6 | Mobile prison: the cage port from Mounts. | Load, carry, unload and lock-pick a prisoner. Saves keep them. |
| M7 | Mobile base: after PR #2 merges. Native joint (b2) or upstream joint, and wider paths. | Heavy, long towable without wobble. |

### Risks

| Risk | Impact | Mitigation |
|---|---|---|
| VF renames or reshapes internals (`VehiclePhysics.Step`, `Hold`, `Vehicle.Body`, `VehicleTag`) | Towing stops | Fail safe (Harness pattern); pin the VF version in `meitou.json`; upstream API (d). |
| The local VF clone is behind: its `v0.4.3` tag is `c2fabd5`, but upstream's `v0.4.3` now points to `6e5c5fc`, and `main` has a fuel rework (`3d3648b`, 2026-12-25) | We build against stale internals | Re-clone before M1; build against the Workshop version. |
| Explicit spring unstable for heavy trailers | Wobble, explosions | Cap the force, use critical damping, move to the native joint (b2). |
| Trailer with `Braking = 0` rolls away on slopes when unhitched | Lost trailers | A small brake impulse while unhitched and slow (a damping `ShoveVehicle`), or a `Braking` toggle by component refit. Probe in M0. |
| VF avoidance sees the trailer as an obstacle and swerves or refuses to reverse into it | Odd driving | Watch it in M1. Patch avoidance to skip the tower's own trailer, or ask upstream. |
| Body-to-body contact at the hitch damages both (`VehicleCrashes`) | Self-damage | Pair contact exclusion. |
| Off-tracking into rocks and buildings; the tower's path ignores the trailer | Stuck trailers | Short drawbars; gate on "trailer stuck" (speed 0 while the tower pulls), then the stuck message. |
| A teleport of one vehicle (recover, deck carriage, `PlaceVehicle`) | The joint yanks | Unhitch automatically when the hitch gap jumps past 5 in one tick. |
| Save and load: the joint's state is not saved | A small settle after a load | Save the link only. The trailer's pose is VF's. Accept a settle, as VF does for contacts. |
| Determinism: static state in patch classes, or iteration over a dictionary | `mod-check` fails | Links in a sorted list owned by the world's system. Patches read the system through `world.SystemOf`. |
| Caged prisoner taken by VF deck or seat code | Prisoner escapes or teleports | Seat guard (already in Harness); check VF deck walkers in M6. |
| PR #2 changes `DeckLevel` | Mobile base rework | Wait for the merge. |
| Licensing: VF is AGPL, and so is our code | None if no code is copied | Public API and docs only; internals named, not copied. The patches are our code. |
