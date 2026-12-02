# Public overframe export validation

A representative creator-provided public export was inspected locally (format version 1, exporter version 0.5.0). ZIP CRC checks and full decoding of each final image succeeded. Each card entry contained cardId, artId, overframeBaseId, bundle, appliedPng and edit-layer metadata. Final images were 704 × 1024 RGBA PNGs. No region field was present.

Use only the final applied PNG and identity metadata for standalone distribution. Do not copy background, subject or subject-mask layers. Preserve the original input unchanged. The regression fixture is synthetic and checks this layout without including any real artwork, original export or game files.

This confirms input structure only; it does not validate C# execution, live game AssetBundle writes, region mapping, external editor synchronization or animation exports. These remain release gates.
