# SaaS-039..041: private task files

Implemented and verified locally on 20 December 2026. API flag `Attachments:Enabled`, browser flag `VITE_ATTACHMENTS_ENABLED`. Off by default in production.

## Rules

- PNG, JPG, GIF, WEBP, PDF, DOCX, XLSX, PPTX, TXT, MD and CSV, up to 10 MB each and 20 per task, inside the company's storage limit.
- The content must match the file type. Files are stored under a random key in a private folder; the original name is only a label.
- Downloads check project access every time and are always sent as downloads, never opened as a page in the browser.
- A file is quarantined until a virus scanner says it is clean. Infected files are rejected.
- Deleted files disappear at once. Their bytes are removed after the company's deleted-content period, and never while legal hold is on.

## Settings

| Setting | Meaning |
| --- | --- |
| `Attachments:Directory` | Private folder, outside the web root. Defaults to `.local/attachments`. |
| `Attachments:ClamAvHost`, `ClamAvPort` | ClamAV daemon. Without one, files stay quarantined. |
| `Attachments:AllowUnscannedInDevelopment` | Lets local files through without a scanner. Ignored outside Development. |

## Before using it on a public host

- The included store is a local folder. It needs a persistent disk shared by every API instance. The free Render profile has no disk, so leave attachments off there. A cloud object store can replace the `IFileStore` interface; no cloud provider has been connected.
- The ClamAV client is tested against its protocol, not against a live scanner. Run the EICAR test file through the real scanner before launch.
- Back up the folder and the database together. Each row keeps a SHA-256 hash, so a restore can be checked file by file.

Apply migration **20261220091729_Platform** (the twentieth) and the matching grants first.

[Current documentation index](../documentation-index.md)
