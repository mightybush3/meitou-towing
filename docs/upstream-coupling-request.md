# DRAFT — not posted. For review before opening an issue on deseven/MeitouVehicleFramework.

**Title:** API request: coupling two vehicles (trailers / towing)

Hi, and thanks for VehicleFramework, and for adding `ShoveVehicle.At` so quickly in #8.

I'm building a small add-on where one vehicle tows another: a trailer behind a car, and later towed turret platforms and mobile prisons. Using only the public API, I have a working prototype. It's a drawbar spring and damper applied once per tick with `ShoveVehicle(..., At = hitch)`, after your step. It's deterministic, saves and loads, and keeps the hitch within about 1 unit (0.1 m) in straight driving, circles and slaloms. It also needs no Harmony patches. A few things can't be done cleanly from outside, though, and I'd rather ask than patch your internals:

1. **Braking on a vehicle with nobody driving it.** An unmanned vehicle holds full brakes, so a trailer needs `Braking = 0` in its definition. Then it can never brake with the tower, and when the tower brakes hard while turning, the pair swings (48° in my test, against 3° alone). A per-vehicle brake input, or a way to say "this vehicle brakes when that one does", would fix it.
2. **Loaded mass.** `ShoveVehicle` takes a velocity change, and a vehicle's current mass, including cargo, isn't public. So cargo in the trailer never slows the tower. Either a read-only `Mass`/`InverseInertia` on the vehicle snapshot, or a shove variant that takes an **impulse** (N·s) instead of a velocity, would do.
3. **A lasting vehicle id.** To save which vehicle is hitched to which, I currently use the vehicle's position in your saved order. That breaks if vehicles are removed. A stable id that survives save and load, like characters' lasting ids, would make links between vehicles safe for any mod.
4. **Teleports while coupled.** `PlaceVehicle`, recovery and deck carriage move one body and not the other, which yanks the hitch. A notification when a vehicle is placed or recovered would let me move or unhitch the partner. Even better would be a way to declare two vehicles coupled, so they're placed together.
5. **Optional, the bigger ask: a native coupling.** For heavy towables (a mobile base is the long-term idea), a real joint in your physics scene would beat once-per-tick shoves. That would be a ball-socket plus swing limit between two vehicles' points, with contact between the pair switched off, and saved and hashed by you. Your `Tether` doc already mentions the two-body case. I'm happy to help test it, or to contribute it if you'd take a PR.

Items 1–4 are small and independent. Any one of them would remove a workaround. Numbers, a headless test course and determinism checks are available if useful.

Thanks for considering it!
