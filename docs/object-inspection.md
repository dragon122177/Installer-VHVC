# Object inspection v0.4.4

Read-only serialized format 22 header, type table and object index parser. Supports both byte orders, optional modern type tree blobs, dependency index skipping, bounds and overlap checks. Reports class IDs, path IDs, object offsets/sizes and best-effort names for Texture2D and TextAsset. Uses a bounded per-bundle temporary expanded file, deleted on close. No object payload decoding, mutation, type-tree interpretation, reference graph resolution or game writes. Class names are not a sufficient criterion for modification.

CLI: inspect-objects <bundle> and inspect-objects-zip <zip>. Creator can summarize classes in its animation ZIP. Other versions fail closed.

Independent local Python inspection of the supplied export: all 14 serialized nodes use version 22 with type trees. Object index counts: 42 total, 14 AssetBundle, 4 Texture2D, 8 TextAsset, 8 MonoScript, 8 MonoBehaviour. No actual assets or object names committed. This verifies the input layout, not execution of the new C# code. Tests include synthetic type-tree and object metadata plus invalid extent. Future work: schema-aware texture/TextAsset payload decoding, dependency checks, round-trip validation and transaction integration.

Format reference: UnityDataTools documentation (https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/unity-content-format.md) and serialized format layout cross-check (https://github.com/K0lb3/UnityPy/blob/master/UnityPy/files/SerializedFile.py). Independent implementation; no external editor source or assets vendored.
