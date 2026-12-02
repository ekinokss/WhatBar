# Upgrade and rollback compatibility

Status: technical investigation. No live account, production database or
production deployment was used.

## Scope

- Source tags: ZapFast `v0.21.1` `92f5eca` and `v0.21.3` `a6f0f62`.
- Profile/archive code and migrations were compared offline.
- A synthetic encrypted old-schema archive fixture is added in the ZapFast
  patch series (`0006-upgrade-safety.patch`); it proves forward schema
  migration keeps rows.
- A real v0.21.1 executable opening a v0.21.3 archive, and a v0.21.3 executable
  opening a v0.21.1 archive, are not qualified.

## Findings

### Schema

There is no archive table/column migration delta between v0.21.1 and v0.21.3.
The v0.21.3 archive diff adds write batching (`Batch` savepoints) and its tests,
not new schema columns. Existing `MIGRATIONS` are additive and run after unlock.

### SQLCipher and SQLite

v0.21.3 moves to SQLCipher 4.20 on SQLite 3.54.1 with libtomcrypt 1.18.2
(`sqlcipher-src`), replacing the older bundled SQLCipher. SQLCipher 4.x
database format and key derivation are intended to remain compatible; the
Windows Credential Manager key is unchanged. This is a technical expectation,
not a qualification of every old file.

### Forward migration

The synthetic fixture creates an encrypted archive with the pre-0.21.3 chat
schema, then opens it with the current archive code. Migrations add the missing
columns and the row survives. The existing migration tests and full library
suite cover the additive schema path.

### Backward opening

Schema-level backward reading is plausible because no columns were removed, but
it is **not established**. v0.21.3 can write state, values or feature data that
v0.21.1 does not understand; restoring only the older executable is not a safe
rollback. Do not promise downgrade compatibility.

### Interrupted migration

Archive migrations use SQLite/SQLCipher transactions, and v0.21.3's write
batching uses savepoints. A write interrupted by a process exit rolls back its
open page transaction; the archive is not intentionally left half-migrated.
The installer journal records installation actions, not archive transactions.
It must never repair or roll back an account database automatically.

## Required recovery plan

Before replacing an official ZapFast with the compatibility build:

1. Ask the user to quit ZapFast.
2. Back up/export the archive **and its Credential Manager key** together; a
   copy of `archive.db` alone cannot be decrypted elsewhere.
3. Record the current executable version and profile paths.
4. Keep the previous signed package for binary rollback.
5. If downgrade is required, treat it as a data-recovery operation with the
   backup; never delete or overwrite the live database to make an old binary
   start.

The installer exposes `PreserveData` and uninstall actions that leave account,
session, archive and settings directories untouched. It does not copy or
restore them automatically.

The installer enforces this plan as an execution precondition whenever an
existing profile is detected and the backend is being installed, replaced or
upgraded. `--recovery-plan` points to a schema-1 JSON plan that names every
detected profile, the archive backup and the credential-key backup. Both backup
files must exist outside the profile and program folder, and their declared
SHA-256 values must match. The installer revalidates the plan before execution
and before resume; it never exports credentials into plaintext files and never
restores account data automatically. The plan proves the operator's independent
backup exists, not that the backup can be decrypted on every future build.

The compatibility backend is installed before the official MSI is removed, but
Windows Installer removal of the official program files is **not** reversible by
this installer. `--replace-official` explicitly accepts that removal; account
data remains untouched.

## Remaining test

A disposable interactive Windows VM should create a synthetic v0.21.1 profile
with the official binary, then run the compatibility build against a copy and
verify forward opening. The reverse test should be recorded as unsupported
unless a safe data snapshot is used. No real WhatsApp account is permitted.
