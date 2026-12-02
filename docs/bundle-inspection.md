# Bundle inspection v0.4.3

Read-only UnityFS 6/7/8 container inspection, combined metadata tables, none/LZ4/LZ4HC compression, bounded sizes, block extent and directory validation. Deep mode decodes all blocks without executing any contents or extracting directory entries. LZMA and unknown layouts are rejected. No authenticity claim is made from metadata hashes. No serialized Unity object parsing, texture replacement, dependency merge or live writes yet.

CLI: inspect-unity <bundle> or inspect-unity-zip <zip>. Creator offers deep inspection of the selected animation ZIP. One temporary seekable file per bundle; memory bounded per block and metadata table.

A local independent Python/LZ4 check of a creator-provided export decoded 14 UnityFS 8 bundles, 6214 LZ4 blocks and 812748896 expanded bytes; metadata described 18 directory entries. This validates the source layout, not the new C# implementation. Synthetic C# tests exercise literals, overlapping matches, invalid offsets, truncation, and a complete uncompressed fixture. Real exports and artwork are not committed. Wait for CI and real C# fixture checks before enabling installation.
