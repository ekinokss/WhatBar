# M8C legal adoption — 2026-12-11

Status: **ADOPTED.** The owner explicitly adopted the final privacy policy and
application terms on 2026-12-11. The live pages were replaced in this revision.

## Adopted live pages

| Page | SHA-256 |
|---|---|
| `docs/privacy/index.html` | `F53C1D8FFA130B5EA73CB9DC371CE5C58763B8D16AA1569A8C53433DCE9B3310` |
| `docs/terms/index.html` | `9D7CB535EE6CDB9654B8A96337F67C0306422C3A2CB6C355B8A38A478D6B2CFC` |
| `store/privacy-policy.html` (Store copy, identical to the live privacy page) | `F53C1D8FFA130B5EA73CB9DC371CE5C58763B8D16AA1569A8C53433DCE9B3310` |

## Corrected disclosure

The external setup disclosure now states that the setup app checks the public
GitHub release list when it opens, regains focus, or the user refreshes the
release list. That check is a read-only HTTPS metadata request to
`api.github.com`; it does not download an executable. The setup downloads and
verifies the selected backend ZIP, prepares a recovery backup and writes a local
setup log only when the user starts an install, migration, update or resume
action.

## Related changes

- The download page now links to the adopted `../privacy/` and `../terms/`
  pages, not proposed documents.
- `docs/privacy/proposed.html`, `docs/terms/proposed.html` and
  `store/privacy-policy.proposed.html` were removed after promotion; their final
  text is preserved in the adopted pages and in git history.
- `docs/public/PRIVACY.md` and `store/PRIVACY-POLICY.md` were updated with the
  same corrected disclosure.
- The application terms remain the Version 1.1 text previously proposed,
  unchanged; only the proposed/adopted status markers were removed.

No Microsoft Store submission was made.
