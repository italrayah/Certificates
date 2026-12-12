# Certificates

Portal for issuing Al Rayah Driving School completion certificates (e.g. *Defensive Driving Course (Motorcycle)*),
printed on A4 landscape with a QR code that anyone can scan to check the certificate is genuine.

.NET 10 MVC, SQL Server (EF Core), its own logins. No connection to the existing portal or its database.

## What staff fill in

| Field | Source |
|---|---|
| Certificate (course) | Picked from the list admins keep under **Certificate types** (English + Arabic name) |
| Name, QID, Nationality | Typed by staff. Name and nationality are printed in capitals; QID must be 11 digits |
| Name (Arabic) | Optional; typed by staff (Arabic letters only); printed above the English name. Left empty: the certificate shows the English name only (also in Excel imports, which mark those rows *No Arabic name*) |
| Certificate number | Automatic, never reused. Per branch, either prefix + 6 digits (`RDSC000025`, one series for the branch) or by course code (`DDA/DRTP/2026/A0001`, see below) |
| Date of issue | Default: day of issue + 2 days, Qatar time (staff may change it) |
| Training period | From / To, typed by staff (required). Must end on or before the date of issue |
| QR code | Automatic: opens `<PublicBaseUrl>/verify/<random code>` |

The design ("Template B") is in `Views/Certificates/_Sheet.cshtml` and `wwwroot/css/certificate.css`: maroon ribbon
with the school seal on the left, the student's name in the centre, a *Certificate details* panel on the right
(number, date of issue, training period, QID, nationality, QR code). Pictures used: `wwwroot/images/logo.png`
(seal), `stamp.png` (stamp) and `signature.png` (Training Manager's signature; the space stays empty until that
file is added, best as a PNG with a transparent background).

If the same QID already has the same certificate, staff are warned and must tick a box to issue another.

## Branches

One portal and one database for several branches, kept fully apart. Each branch (**Branches** page) has its own
English/Arabic name, **number prefix** (`RDSC`, … must differ per branch and from numbers other branches already issued; it can be changed later: new certificates
use the new prefix, numbering continues, and certificates already issued keep their numbers), its
own number series, certificate design, certificate types, imports, emails and history.

- Each login belongs to one branch and only ever sees that branch (enforced in the database layer, so no page can
  show another branch's data). A branch admin manages the types, users and numbering of their own branch.
- Admins with **All branches** (the first admin, and any admin given "All branches") choose the branch in the top
  bar, and manage branches. Only they can set a login's branch.
- The public QR page and the email link page show the branch that issued the certificate.
- Designs are listed in `Services/Branches.cs` (`CertificateDesigns`): each is a partial view + stylesheet + fonts +
  logo. A new branch design is a new entry there. The logo in the top bar follows the branch being viewed.
  - **Template B** (Al Rayah): `Views/Certificates/_Sheet.cshtml`, `css/certificate.css`.
  - **Dallah**: `Views/Certificates/_SheetDallah.cshtml`, `css/certificate-dallah.css`, pictures in
    `wwwroot/images/dallah/` (`certificate-background.jpg` = frame + watermark + logo taken from the designer's PDF;
    `logo.png`; `signature.png` = Academy Manager's signature and `stamp.png` = academy stamp, both transparent PNGs
    made from photos; without a file that part is left empty for signing/stamping by hand). It prints the
    certificate type's **course details** (up to 2 lines per language, set under Certificate types), plus a QR code
    bottom right. The training period is not printed on it (it shows on the QR check page). Layout of the
    designer's final PDF (12-12-2026): nationality left, name in the middle, QID right.
- **Number format** (per branch, on the Branches page; applies to new certificates only):
  - *Prefix + 6 digits*: `RDSC000025`, one running series for the branch (Al Rayah). Numbering page: continue
    after old certificates.
  - *Course code*: `DDA/DRTP/2026/A0001` = prefix / the certificate type's **course code** (set under Certificate
    types, required, different per course) / year of the certificate date / letter + 4 digits. Each course code has
    its own series per year, starting at A0001 every year; after A9999 comes B0001 (up to Z9999). The counters are
    rows `Certificate:<branch>:<code>:<year>` in `NumberCounters`, made on first use. Numbering page: the next number
    of each course this year, and "continue a course's numbers" (e.g. A0150 after paper certificates; it can't go
    back to a number already used). File names turn the `/` into `-` (`DDA-DRTP-2026-A0001 - NAME.pdf`).
- Upgrading: the `Branches` migration puts everything that existed into branch 1 (Al Rayah, prefix `RDSC`); its
  numbering carries on. Existing staff logins go to branch 1; existing admins become *All branches* admins.

## Excel import (bulk)

**Excel import** → choose the certificate → upload an `.xlsx` (first sheet, headings **Name**, **Name (Arabic)**,
**QID**, **Nationality** in any order; up to 1000 rows; *Arabic Name* / *الاسم بالعربي* are also recognised). A
**Download Excel template** button gives a blank sheet with the QID column already set to text.

The training period is typed once on the check page and printed on every certificate of the import. When students
have different periods, fill the optional **Training From** / **Training To** columns (in the template); those rows
keep their own dates (07/12/2026, 7 Dec 2026 or real Excel dates; day before month).

The next screen checks every row before anything is issued: missing name/nationality, QID not 11 digits, the same
QID twice in the file (all skipped), and students who already have this certificate (skipped unless ticked).
**Issue** gives the good rows consecutive numbers in one go and opens them all for printing, one A4 page each.
Every import is listed under *Recent imports* with **Print all** to print the batch again.

## Sending by email

Always from the no-reply mailbox (Microsoft 365, same setup as the complaints portal), sent by the server in the
background at about 25 a minute (Microsoft's limit is ~30), so staff never wait. Each email has a button to a page
(`/c/{secret code}`, no login) where the recipient views the certificates and downloads them as PDF; big sets are
split into parts of 100. The link's code is separate from the QR code. Cancelled certificates are left out.

- **One certificate**: *Send by email* box on the certificate page; type the address.
- **A whole batch to one address** (e.g. the company): one email with all of them.
- **Each to its own address**: download the batch's email sheet (already lists the certificates), type the emails,
  upload it, check, send. Rows with the same address become one email.
- **History**: *Email* button sends everything matching the filters to one address.
- **Emails** page: every email with Waiting / Sent / Failed, how often the link was opened, *Retry* for failures.

On a laptop (`Mail:Mode` = `Folder`) emails are saved as .html files in `App_Data\Mail` instead of being sent.

## Pages

- **New certificate** → saves and opens the certificate. **Print / Save as PDF** uses the browser's print
  (choose *Save as PDF* or the printer; the page is already set to A4 landscape with no margins).
- **Issued**: search by number, name or QID; reopen and reprint any certificate (always the same number and date).
- **/verify/{code}** (public, no login): shows *Valid*, *Cancelled* or *Not found*, with the QID partly hidden.
- Logins: there is no sign-up. Only an admin creates logins (**Users → Add user**), and can reset a password or
  deactivate a login there. Staff logins issue and print; admin logins also see the admin pages below.
- Admin only: **Certificate types**, **Users**, **Numbering** (set the next number, e.g. continue after old
  certificates), and **Cancel certificate** on a certificate page (its QR then shows *Cancelled*).

## Installable app (PWA)

`wwwroot/manifest.webmanifest` (name, icons in `wwwroot/icons`, shortcuts), `wwwroot/sw.js` (service worker) and
`wwwroot/js/pwa.js` (registration + **Install app** button). The service worker keeps only static files (css, js,
images, icons, fonts, PDF libraries) and never stores pages, so no certificate or student data stays on the device;
without a connection it shows `wwwroot/offline.html`. Change `VERSION` in `sw.js` when its caching rules change.
Installing needs https (or localhost).

Certificates keep the course names they were printed with, so renaming a type never changes old certificates.

## Settings (`appsettings.json`, section `Certificates`)

| Key | Default | |
|---|---|---|
| `NumberDigits` | `6` | (the prefix is set per branch on the **Branches** page) |
| `IssueDateOffsetDays` | `2` | |
| `TimeZone` | `Asia/Qatar` | decides what "today" is |
| `PublicBaseUrl` | empty | **Set on the server** (live: `https://training.rds.qa`). Empty = the address the portal was opened with, so QR codes printed from `localhost` only work on that PC |

## Run locally

```powershell
powershell -ExecutionPolicy Bypass -File tools\dev-run.ps1
```

Opens on http://localhost:5240 using LocalDB database `Certificates` (created and migrated automatically).
On the first start it creates a local admin `test-admin`; the password is in `tools\TestLogins.local.txt`
(git-ignored). Or open `Certificates.sln` in Visual Studio and run `Certificates.Web` (profile *http*);
the first admin then comes from user-secrets `Seed:AdminUserName` / `Seed:AdminPassword`.

Fonts (Amiri, Cinzel Decorative, Cairo, Cormorant Garamond, Poppins) load from Google Fonts, so the PC printing
needs internet access.

## Deploy

Full step-by-step guide for the server admin: [deploy/DEPLOY.md](deploy/DEPLOY.md), with the database scripts
`deploy/01_CreateDatabase.sql` and `deploy/02_CreateTables.sql`.

In short: create the database (scripts), install the .NET 10 Hosting Bundle, publish `src/Certificates.Web` to
IIS, create `appsettings.Production.json` on the server (connection string, `PublicBaseUrl`, first admin), sign in,
change the password, remove `Seed:AdminPassword`, set **Numbering**, add staff under **Users**.

## Tests

```powershell
dotnet test
```
