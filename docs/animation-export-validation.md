# Animation export validation

A public creator export was inspected locally. It contained 14 files under 0000/<two hex characters>/<eight hex characters>, plus Installation.txt at root. All 14 were UnityFS format 8; declared total sizes matched ZIP entry lengths and ZIP CRC checks passed. The supplied overframe manifest and animation ZIP had no duplicate bundle IDs across components. This confirms packaging compatibility, not logical dependency independence or safe replacement in a live game.

The builder validates basic UnityFS magic, format, bounded header strings and declared sizes. It preserves payload bytes and omits old installation instructions. All animation files are retained, including small auxiliary files. No original payloads or artwork are committed. Synthetic tests verify header rejection, instruction exclusion and unchanged bytes.

Still required: full Unity object/dependency inspection, official and third-party asset conflict detection, TCG/OCG verification, runtime backup and transactional installation, and actual Windows/Linux tests.
