# GitHub Pages privacy-policy hosting

Status: page prepared; GitHub Pages is **not enabled** for the repository yet.

## Proposed public URL

`https://ekinokss.github.io/WhatBar/privacy/`

The static page is at `docs/privacy/index.html` in this branch. It is the same
policy as `store/PRIVACY-POLICY.md`, with the assigned publisher `ekinoks` and
Store ID `9NFQV9LL7GX1`.

## Deployment plan (owner, free)

1. Merge this preparation branch to `main` through the normal reviewed PR.
   GitHub Pages can only serve a branch that exists; do not point it at a
   disposable worktree branch.
2. Open the repository **Settings → Pages**.
3. Under **Build and deployment**, choose **Deploy from a branch**.
4. Select branch `main` and folder `/docs`, then save.
5. Wait for the Pages deployment to finish.
6. Open `https://ekinokss.github.io/WhatBar/privacy/` in a private browser window
   and confirm it is public over HTTPS.
7. Paste that exact URL into Partner Center's privacy-policy field.

No custom domain, paid hosting, analytics or third-party service is required.
If the owner later adds a custom domain, update Partner Center and the policy
copy consistently.

## Verification before submission

- [ ] URL returns HTTP 200 over HTTPS without authentication.
- [ ] Page text matches `store/PRIVACY-POLICY.md`.
- [ ] Publisher `ekinoks` and Store ID `9NFQV9LL7GX1` are correct.
- [ ] No test credentials, account data or private evidence is present.
- [ ] The page remains available for as long as the Store listing is live.

Do not paste the proposed URL into Partner Center until step 6 passes.
