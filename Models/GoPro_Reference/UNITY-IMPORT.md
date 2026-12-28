# GoPro: Unity integration

Imported into BAS_VR / Unity 6000.3.7f1 through the running Editor CLI.

## Project assets

- `Assets/_GAME/3D_Models/GoPro/GoPro_Camera.fbx` — 4,500 triangles.
- `Assets/_GAME/3D_Models/GoPro/GoPro_Mount.fbx` — 2,500 triangles.
- `Assets/_GAME/3D_Models/GoPro/Textures/` — shared 2048² BaseColor, Normal and MetallicSmoothness.
- `Assets/_GAME/3D_Models/GoPro/GoPro_Plastic.mat` — shared opaque URP Lit material.
- `Assets/_GAME/Prefabs/NewParts/GoPro/` — two independent grabbable part prefabs.
- `Assets/_GAME/0_Scripts/ASSYMBLY_System/DOMAIN/Parts/NewParts/GoPro/` — PartConfig assets.

The prefabs reference the FBX meshes directly, not separate baked `.asset` mesh copies. The mount FBX contains `GoPro_Mount_Lower` (1,724 triangles) and `GoPro_Mount_Upper` (776 triangles). The original FPV camera remains in the catalogue. Both new parts are in Electronics (`OtherParts`) and registered with Addressables and all six AssemblyInstaller scene registries.

## Scale and axes

At scale (1,1,1), the camera measures approximately **74 × 49 × 48 mm**, including its protruding lens. Mount bounds including the thumbscrew are approximately **77 × 49 × 33 mm**. These are visual estimates from the reference, not engineering dimensions. The camera lens faces Unity **+Z**, with **Y up**. Pivots are at the camera's lower mounting plane and at the mount's base.

FBX export: meters, scale 1, applied unit scale, `FBX_SCALE_UNITS`, `axis_forward=-Z`, `axis_up=Y`, baked static space transform, selected mesh only, no animations. Unity: Scale Factor 1, Convert Units enabled, **Bake Axis Conversion disabled** because the export already bakes the axes. Imported normals and MikkTSpace tangents. World bounds and triangle counts were checked in Unity and by a Blender FBX round trip.

## Material

BaseColor is sRGB. Normal is imported as a Normal Map. MetallicSmoothness is linear: R = metallic, A = smoothness, G/B unused. URP Lit reads smoothness from the metallic map alpha. Android imports use ASTC 6×6, mipmaps, 2048 maximum resolution, and no CPU-readable texture copies. No extra runtime camera, light or update loop was added.

## Sockets

Each of the 15 body prefabs has an ordinary `SocketView` / `HoverOnlySocketInteractor` socket `mount/CameraMount/0`, accepting the appended `PartType.CameraMount` enum value. Positions are sampled from the visible upper-front mesh surface; invisible legacy helper meshes are excluded. The mount has `mount/Camera/0`, accepting `PartType.Camera`, at its upper platform. The camera retains the existing Camera part type and interaction setup.

The sockets are static prefab transforms. Reprojection after body shape deformation and a custom mounting system are deferred, as requested. Strongly curved or open legacy bodies may need manual socket refinement for a full flat contact patch.

## Editing later

Import either FBX from the project into Blender and retain its object names, UVs, dimensions and mounting pivots. Export back over the same file while preserving the Unity `.meta` file. FBX texture references use the adjacent `Textures/` directory. The current editable Blender scene, including the high-detail bake sources, is `Models/GoPro_Reference/GoPro_Articulated.blend`; the earlier unsplit checkpoint is also retained.

## Articulated mount properties

The centered hinge is 35 mm above the base. The lower mesh, fixed fork, axle screw and handle stay fixed. The upper platform and camera socket are children of `UpperPivot`; an installed camera is a child of that socket and follows both yaw and tilt automatically. One ordinary Rigidbody belongs to the whole part; no physics joint or extra Rigidbody was added.

Select the mount in the part panel. Buttons adjust yaw/tilt in 5° steps, with reset and an angle/properties page toggle. The green arc controls yaw; the red arc controls tilt. Yaw is a full rotation around the base's up axis, followed by tilt about the yawed hinge's right axis. Tilt is limited to ±60°. These are visual adjustments, without collision-driven articulation limits.

Angles are stored in the part domain and save data, restored in load/undo/redo, and copied during duplication. Older saves default to zero angles. Continuous handle movement updates cached transforms only; release commits one geometry notification and undo snapshot. The gizmo has two shared unlit arc renderers and primitive colliders, active only while the selected mount's handles are shown. The split adds one mount renderer; the mesh/texture budget stays unchanged. UVs, triangles and split normals were preserved, so rebaking for this mesh separation was unnecessary.

`Tools > BAS VR > Setup GoPro Mount Adjustment` configures the prefab and the populated scene part panels. `Verify GoPro Mount Adjustment` runs isolated Edit Mode integration checks, including attachment to a body, a camera on the moving socket, JSON/legacy restoration, actual undo/redo, button actions, both XR arc drags, deselection cleanup and subscription disposal.

See `GoPro_Articulation_QA.json` and `Unity_GoPro_Articulation.png`. Preview columns: neutral; yaw +45° / tilt +30°; yaw −45° / tilt −30°. Physical PICO testing remains pending.

After changing topology or smoothing, rebake the normal map. The material uses the shared atlas, so repacking UVs requires updating the textures for both parts. `Tools > BAS VR > Setup GoPro Camera and Mount` refreshes imports/prefabs/menu previews; existing body socket positions are preserved. `Validate GoPro Parts` verifies size, FBX links, triangle budget, materials, menu entries, Addressables and sockets.

## Verification

Compilation succeeded with no errors; existing unrelated project warnings remain. Imported bounds, 7,000-triangle budget, unit transforms, shared material, Electronics entries, 15 body sockets and six scene registries passed Editor validation. See `Unity_Integration_QA.json`, `Unity_GoPro_Preview.png` and `Unity_BodyMounts_Contact.png` (body names follow the report order).

VR hand interaction and performance on a physical PICO headset have not been tested. Source geometry contains intentional assembled component overlaps; no claim of a watertight manufacturing mesh is made.
