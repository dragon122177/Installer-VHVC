# Component import v0.4.5

Separate Overframes (.overframes) and Standard Card Artwork (.zip) entries. All categories may be left empty, with optional-on public defaults in the Creator. At least one nonempty component is needed. Old v2 Card Artwork labels remain readable as Overframes. Standard-card payloads use the existing generic bundle category representation, distinct from PNG-based overframes. 

ZIP importer accepts a direct xx/8hex structure or one common wrapper path, including 0000 and named collection folders. Reject mismatched prefixes, duplicate IDs, unexpected non-text files, multiple roots and unsafe ZIP paths. Original .txt/.md files are not included. Optionally collect only matching code/name lines from text notes for standard cards, omitting unrecognized codes, conflicting labels and unrelated prose; combine into one README with creator text. Source files remain unchanged. No real source archives are committed. Synthetic tests cover these cases. No live installation or texture replacement enabled yet. Diagnostics are collapsed by default in the Creator.

The uploaded example was checked locally for ZIP CRC, matching IDs and UnityFS headers. New C# import and UI are not confirmed until CI and desktop validation.
