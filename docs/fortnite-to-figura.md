# Fortnite Porting → Figura (NeoForge 1.21.1)

## Primary target

Figura is the preferred Minecraft target for Fortnite outfit models.

The relevant Minecraft build is Figura `0.1.6+1.21.1` for NeoForge. Figura accepts Blockbench `.bbmodel` mesh geometry and packages avatars as ZIP files. That is a better match for Fortnite's triangle-based skeletal meshes than CPM's cube-only geometry.

- Mod: https://modrinth.com/mod/figura
- NeoForge 1.21.1 release: https://modrinth.com/mod/figura/version/AvgeQoZm
- Blockbench workflow: https://docs.figuramc.org/start_here/BlockBench
- Avatar ZIP format: https://docs.figuramc.org/start_here/Avatar%20File%20Format

## Implemented in this branch

### Output and geometry

- `FiguraAvatarWriter` creates a Blockbench 4.10 free-format project containing native mesh elements and embeds the atlas PNG as a data URI.
- The Blockbench writer supports Figura's recognised player group names (`Head`, `Body`, `RightArm`, `LeftArm`, `RightLeg`, and `LeftLeg`). The current Fortnite part mapping emits `Head` for head/face/hat parts and `Body` for body/backpack/tail/gameplay parts; limb-specific mapping is not implemented yet.
- `FiguraMeshConverter` reads a Fortnite `SkeletalMeshDto`, uses the first non-Nanite LOD, converts triangle indices and UV coordinates, and maps Unreal centimetres to Blockbench model units.
- `FiguraTextureAtlasBuilder` packs diffuse maps into one power-of-two PNG atlas. It uses a 2048-pixel atlas width, a 4096-pixel maximum height, and scales source maps down to a maximum side of 512 pixels.

### Fortnite outfit extraction

- `ExportContext.ExportFiguraOutfit` resolves the Outfit's `BaseCharacterParts`, with the same HeroDefinition specialization fallback used by the normal Outfit exporter.
- Each character part's skeletal mesh and material slots are read.
- Character-part `MaterialOverrides` are applied to the atlas material lookup.
- BaseColor/diffuse textures are resolved through CUE4Parse's layered material-parameter resolver; a material tint fallback is used if a texture cannot be found or decoded.
- The exporter writes one local `.zip` avatar per selected Outfit.

### UI

The Assets export menu now includes **Minecraft (Figura)**. The option currently accepts Outfit selections only, prompts for an output folder, and writes Figura avatar ZIPs there. For automatic discovery, choose the Minecraft instance's `.minecraft/figura/avatars` folder as the destination.

## Local use and multiplayer size limit

Figura recognises a ZIP avatar containing `avatar.json` and Blockbench `.bbmodel` files. Avatars placed in `.minecraft/figura/avatars` are available in the local Figura wardrobe.

Multiplayer is a separate step: Figura uploads the equipped avatar to its cloud backend for other Figura users to see. Figura's current default avatar-size limit is 100 KiB. A detailed Fortnite mesh plus its texture atlas will likely exceed that limit, so this initial exporter should be treated as a **local-avatar workflow** until a much more aggressive low-poly/low-resolution preset is implemented and measured against the cloud limit.

## Current limitations

This is an initial static-model exporter, not a faithful Fortnite skeletal-animation port.

1. **No Fortnite bone weights or live deformation.** The first version exports the reference-pose mesh as static geometry. Meshes are attached to Figura's broad player groups; they do not follow Fortnite's original per-bone skinning.
2. **No emotes.** Emote montages, animation curves, notifies, and timing are not converted yet.
3. **No edit styles yet.** The exporter currently resolves the outfit's base character parts and their material overrides. ItemVariant/style selection and mesh replacement styles need a separate pass.
4. **Diffuse-only material baking.** Normal, roughness, metallic, emissive, opacity, and Fortnite-specific material parameters are not yet combined into Figura render layers.
5. **No automatic body-pivot calibration.** The Unreal-to-Blockbench scale and axis conversion are in place, but the first in-game test is still needed to tune the root alignment and head/body pivots for real outfits.
6. **Texture reduction.** Atlas inputs are downscaled to a maximum 512-pixel side and packed into a 2048 × up-to-4096 atlas. Very complex outfits may need atlas-size and padding tuning.

## CPM remains available as a secondary format

The native CPM writer is still in the branch at:

`src/FortnitePorting.Exporting/Minecraft/CpmModelWriter.cs`

CPM is useful as a secondary, more cube-oriented export. It is not the recommended primary target for Fortnite skins because arbitrary triangle meshes must be approximated as cubes and therefore lose surface detail.

## Validation status

The current branch has not yet been compiled or tested in Minecraft. The local execution environment used for this implementation does not have the .NET 10 SDK installed, and GitHub Actions has not reported a run for the branch head. Treat this as an implementation checkpoint, not a confirmed working release.

## Validation checklist

Before calling this feature stable:

- Build the full `.NET 10` solution with the repository's Windows GitHub Actions workflow.
- Export a simple Outfit first, then a multi-part Outfit with several materials.
- Import the ZIP through Figura on Minecraft 1.21.1 NeoForge.
- Check scale, facing direction, root alignment, texture orientation, transparency, and atlas UV seams.
- Test multiple outfits with duplicate display names and confirm files do not overwrite each other.
- Only after static models work, add skeleton-aware parent transforms and animation conversion.

The exporter is intended for local conversion of assets the user has access to. The generated avatar ZIP contains Fortnite-derived model and texture data; do not redistribute those files unless the relevant rights allow it.
