# Rayah Certificates

Portal for issuing Al Rayah Driving School completion certificates (e.g. *Defensive Driving Course (Motorcycle)*),
printed on A4 landscape with a QR code that anyone can scan to check the certificate is genuine.

.NET 10 MVC, SQL Server (EF Core), its own logins. No connection to the existing portal or its database.

## What staff fill in

| Field | Source |
|---|---|
| Certificate (course) | Picked from the list admins keep under **Certificate types** (English + Arabic name) |
| Name, QID, Nationality | Typed by staff. Name and nationality are printed in capitals; QID must be 11 digits |
| Certificate number | Automatic: `RDSC` + 6 digits (`RDSC000025`), one after another, never reused |
| Date | Automatic: day of issue + 2 days, Qatar time |
| QR code | Automatic: opens `<PublicBaseUrl>/verify/<random code>` |

If the same QID already has the same certificate, staff are warned and must tick a box to issue another.

## Excel import (bulk)

**Excel import** → choose the certificate → upload an `.xlsx` (first sheet, headings **Name**, **QID**,
**Nationality** in any order; without headings columns A, B, C are used; up to 1000 rows). A
**Download Excel template** button gives a blank sheet with the QID column already set to text.

The next screen checks every row before anything is issued: missing name/nationality, QID not 11 digits, the same
QID twice in the file (all skipped), and students who already have this certificate (skipped unless ticked).
**Issue** gives the good rows consecutive numbers in one go and opens them all for printing, one A4 page each.
Every import is listed under *Recent imports* with **Print all** to print the batch again.

## Pages

- **New certificate** → saves and opens the certificate. **Print / Save as PDF** uses the browser's print
  (choose *Save as PDF* or the printer; the page is already set to A4 landscape with no margins).
- **Issued**: search by number, name or QID; reopen and reprint any certificate (always the same number and date).
- **/verify/{code}** (public, no login): shows *Valid*, *Cancelled* or *Not found*, with the QID partly hidden.
- Logins: there is no sign-up. Only an admin creates logins (**Users → Add user**), and can reset a password or
  deactivate a login there. Staff logins issue and print; admin logins also see the admin pages below.
- Admin only: **Certificate types**, **Users**, **Numbering** (set the next number, e.g. continue after old
  certificates), and **Cancel certificate** on a certificate page (its QR then shows *Cancelled*).

Certificates keep the course names they were printed with, so renaming a type never changes old certificates.

## Settings (`appsettings.json`, section `Certificates`)

| Key | Default | |
|---|---|---|
| `NumberPrefix` | `RDSC` | |
| `NumberDigits` | `6` | |
| `IssueDateOffsetDays` | `2` | |
| `TimeZone` | `Asia/Qatar` | decides what "today" is |
| `PublicBaseUrl` | empty | **Set on the server** (e.g. `https://certificates.rds.qa`). Empty = the address the portal was opened with, so QR codes printed from `localhost` only work on that PC |

## Run locally

```powershell
powershell -ExecutionPolicy Bypass -File tools\dev-run.ps1
```

Opens on http://localhost:5240 using LocalDB database `RayahCertificates` (created and migrated automatically).
On the first start it creates a local admin `test-admin`; the password is in `tools\TestLogins.local.txt`
(git-ignored). Or open `RayahCertificates.sln` in Visual Studio and run `Certificates.Web` (profile *http*);
the first admin then comes from user-secrets `Seed:AdminUserName` / `Seed:AdminPassword`.

Fonts (Cairo, Poppins, UnifrakturMaguntia) load from Google Fonts, so the PC printing needs internet access.

## Deploy

1. Create an empty database (e.g. `RayahCertificates`) and a SQL login for it.
2. Publish `src/Certificates.Web` to IIS (ASP.NET Core Hosting Bundle for .NET 10).
3. Copy `appsettings.Production.json.example` to `appsettings.Production.json` next to the app and fill in the
   connection string, `PublicBaseUrl` and the first admin (`Seed:*`). Tables are created on first start.
4. Sign in, change the admin password, remove `Seed:AdminPassword` from the file, set **Numbering** if the
   certificates should continue from an earlier number, and add staff under **Users**.

## Tests

```powershell
dotnet test
```
