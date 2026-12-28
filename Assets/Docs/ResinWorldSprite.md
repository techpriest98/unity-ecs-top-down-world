# Pine resin world sprite

Generated with the built-in image generation tool, using Art/UI/Icons/resin.png
as the edit reference. Final output: Art/UI/Icons/resin_world.png, 32x12 RGBA.
Nearest-neighbour preparation and hard alpha are reproducible with
Tools/ItemGraphEditor/Editor/PrepareResinWorldSprite.ps1.

Prompt: Create the supplied pine resin icon's ground-world counterpart: one
flattened irregular amber lump, low oblique top-down view, matching orange
outline, ochre shadows and pale yellow highlights. Crisp pixel art on a logical
32x12 canvas, centered with transparent margins; no text, ground, cast shadow,
extra objects or soft edges.

PineResin references resin.png for its icon and resin_world.png for its world
sprite. Stick retains its existing texture GUIDs. These PNGs use Single sprite
import, Point filtering and no texture compression. No source stick art changed.

Stale resin/stick entries were removed from the assigned saved world atlas so
the renderer falls back to the current source textures instead of old pixels.
Rebuild World Item Atlas from ItemDatabase and assign it to Item Library
Authoring to batch these sprites again. Other atlas entries remain intact.
