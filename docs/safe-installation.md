# Safe Installation Engine v0.3.0

Scope: fixture-only transactions. This milestone implements an independent filesystem transaction primitive and logical registration merge, not a live Master Duel installer. The fixture marker is a safety boundary for development, not a security sandbox. No UI or CLI command invokes live writes.

Prepare: validate unique bundle IDs, hashes, existing expected state and fixture root. Copy and flush new payloads and immediate prior bytes into transaction directory. Write journal before any target modifications.
Apply: acquire exclusive workspace lock; stage each target in the same directory, verify before move and after move. Journal Prepared / Applying / Committed. An exception invokes reverse-order conditional recovery.
Recover: restore original bytes only if current target still matches installed hash; remove only newly created files still matching the new hash. If newer bytes are present, keep them and report RecoveryRequired. Recovery can be retried. No other unfinished transaction may apply.
RegistrationMerge: preserve all existing rows and append new unique art IDs. Identical entries are idempotent; conflicting base IDs and malformed duplicates are rejected. No binary parsing or writing.

Limitations: no live Unity object writer, gate decoder/encoder, shared animation merge, regional resolution or cross-process game lock. File hash checks cannot eliminate races with unrelated external writers. Durable file flush and same-directory moves are used; full power-loss durability, directory fsync, disk exhaustion and real OS behavior need testing. No automatic crash recovery invoked at UI startup yet. Test fixtures include no actual game files. No external editor database is modified.

Build: Start-VCVH.bat launches source, Build-VCVH.bat publishes self-contained Windows executable after checks, CI packages Windows/Linux desktop Creator. These outputs are not collection installers. Verify actual build before distribution.
