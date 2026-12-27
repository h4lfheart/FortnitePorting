# Fortnite Porting → Customizable Player Models

## Role in this project

CPM is now a secondary output target. The preferred target for Fortnite outfits is Figura, documented in [fortnite-to-figura.md](fortnite-to-figura.md), because Figura accepts Blockbench mesh geometry while CPM's native model format is cube-based.

The native CPM writer remains available in this branch as a future optional export path. It is not wired into the main **Minecraft (Figura)** menu option.

## Target workflow

1. The user selects a Fortnite Outfit and chooses **Export to MC**.
2. Fortnite Porting resolves the outfit's character parts and the selected style data.
3. Each skeletal mesh is read from the existing CUE4Parse `SkeletalMeshDto` LOD data.
4. The converter builds a static, Minecraft-scale representation and combines the materials into one CPM skin texture.
5. The result is written as a local `.cpmmodel` file, ready for CPM's Models menu.

The first version should target static outfit display. Emotes, edit styles, and Fortnite animation playback are later milestones.

## CPM format constraints

- CPM's native model geometry is cube-based; it does not store arbitrary triangle meshes or a Fortnite skeletal rig.
- The portable model should map generated cube groups to CPM's Head, Body, LeftArm, RightArm, LeftLeg, and RightLeg roots.
- The model's texture is a single CPM texture sheet. Fortnite material textures therefore need to be baked/combined into one atlas with corrected UVs.
- CPM's default maximum cube count is 256. The mod can be configured to allow more, but the exporter should target 256 by default.
- CPM's own local-model exporter uses a 30 KiB inline payload buffer. The writer deliberately enforces this limit and does not create external overflow links.
- A practical first converter will need a mesh-to-cuboid approximation (for example, surface voxelization followed by box merging), then texture baking. It cannot be a lossless mesh conversion.

## Implementation stages

### 1. Native file writer (this branch)

- Serialize CPM cube blocks, root bindings, the skin texture block, the end block, and the outer `.cpmmodel` container.
- Preserve CPM's big-endian fields, variable integers, model header, and checksum.
- Reject invalid parent references, cube IDs, out-of-range coordinates, mismatched PNG dimensions, and oversized payloads.

### 2. Fortnite geometry and material conversion

- Start from the Outfit's Body/CharacterPart meshes produced by the existing Fortnite Porting asset pipeline.
- Read LOD0 positions, triangle indices, material sections, UVs, bone influences, and reference-bone data while the DTO is alive.
- Map bone groups to CPM player roots. Bake the first version in a neutral/static pose rather than pretending that CPM can reproduce the Fortnite rig.
- Voxelize/simplify the surface to a conservative cube budget and bake material base-color textures into one atlas.

### 3. UI and export destination

- Add `EExportLocation.Minecraft` only after stages 1–2 can write a valid outfit end-to-end.
- Route that target to a folder destination and write one `.cpmmodel` per selected outfit.
- Keep the existing Blender, Unreal, Assets Folder, and Custom Folder export paths unchanged.

### 4. Validation

- Test exported files in the CPM Models menu on the supported Minecraft version(s).
- Test a small/simple Outfit first, then layered outfits and styles.
- Verify model scale, pivot alignment, UVs, cube count, and payload size.

## Asset-use note

The output contains Fortnite game assets. The exporter should remain a local conversion tool; users should not redistribute Fortnite meshes, textures, or generated outfit files unless they have the necessary rights.
