# Publishing the Certificates portal

Portal for issuing, printing and verifying Al Rayah certificates. ASP.NET Core **.NET 10** web app on IIS, with its
own SQL Server database. Files in this folder:

| File | For | What it does |
|---|---|---|
| `01_CreateDatabase.sql` | Server admin | Creates the empty `Certificates` database and gives the portal's SQL login access |
| `02_CreateTables.sql` | Developer | Creates the tables in that database (safe to run again) |
| `DEPLOY.md` | Both | This guide |

---

## Part A1: empty database (server admin)

1. Open **SQL Server Management Studio** on the database server, signed in as a sysadmin.
2. Open `01_CreateDatabase.sql`. At the top, check the two values:
   - `@DbName`: `TrainingCertificates` (the live database, on the same SQL Server as the complaints portal)
   - `@Login`: the existing SQL Server login the portal should use (for example `devsqluser`).
     The login must already exist; the script stops with a message if it doesn't.
3. Run it (F5). Expected: *Database Certificates created* and *Login … can now use Certificates*.

The login gets read, write and table-change rights (db_datareader, db_datawriter, db_ddladmin), not db_owner.
The table-change right lets the developer create the tables (A2) and later versions of the portal add new tables
or columns by themselves when published.

If the database was created another way, the login still needs those three rights on it (or db_owner).

## Part A2: tables (developer)

1. In SSMS, connect to the database server with the portal's SQL login (or your own login that can create tables).
2. Open `02_CreateTables.sql`. It starts with `USE [TrainingCertificates]`; change that line if the database has another name.
3. Run it (F5). It ends without errors.
   On a database that already has the tables (for example the live one), running it again only adds what a newer
   version needs (for example the *Training From / To* columns, the *Branches* table and the Arabic name, or the
   course detail lines of certificate types) and
   changes nothing else. Existing certificates, types and staff are put in branch 1 (Al Rayah, prefix RDSC).
4. Check: the database now has 9 tables (`Branches`, `Certificates`, `CertificateTypes`, `ImportBatches`, `MailOutItems`,
   `MailOuts`, `NumberCounters`, `Users`, `__EFMigrationsHistory`). Refresh the *Tables* folder in Object Explorer to see them.

Skipping A2 also works: on its first start the portal creates the same tables itself, as long as its login has the
table-change right. Running the script first just shows any permission problem before the site goes live.

---

## Part B: web server (server admin, once)

1. **Install the ASP.NET Core 10 Hosting Bundle** on the web server (from Microsoft's .NET 10 download page,
   "Hosting Bundle" under ASP.NET Core Runtime), then run `iisreset` in an administrator command prompt.
   Without it the site shows *HTTP Error 500.19* or *500.31*.
The live site: IIS site **`TrainingCertificates`**, address **`https://training.rds.qa`**. The names below are
examples; use the real folder and pool names of that site.

2. **Create the site folder**, for example `D:\Sites\TrainingCertificates`.
3. **Application pool** (IIS Manager > Application Pools > Add):
   - Name: `TrainingCertificates`
   - .NET CLR version: **No Managed Code**
   - Pipeline: Integrated
   - Advanced Settings: **Load User Profile = True** (keeps users signed in when the pool restarts)
4. **Website** (IIS Manager > Sites > Add Website):
   - Site name `TrainingCertificates`, application pool `TrainingCertificates`, physical path `D:\Sites\TrainingCertificates`
   - Binding: **https**, port 443, host name `training.rds.qa`,
     with the SSL certificate for that name. Optionally also an **http** port 80 binding for the same host name
     (the portal sends http visitors to https).
5. **Folder permission**: give `IIS AppPool\TrainingCertificates` *Read & execute* on the site folder.
6. **DNS**: point the address to this server. The `/verify/...` pages must be reachable **from the internet**,
   because anyone who scans a certificate's QR code with a phone opens them.

---

## Part C: publish the files (developer)

In Visual Studio, open `Certificates.sln`:

1. Right-click **Certificates.Web** > **Publish** > **Folder** > Finish.
2. **Show all settings**: Configuration **Release**, Target framework **net10.0**,
   Deployment mode **Framework-dependent**, Target runtime **Portable** (or win-x64). Save.
3. Click **Publish**. Copy everything from the publish folder (`bin\Release\net10.0\publish\`) to
   the `TrainingCertificates` site folder on the server.
   (Web Deploy works too, as for the other portals: Publish > Web Server (IIS) > Web Deploy.)

Like the complaints portal, the publish **includes `appsettings.Production.json`** from the project folder
(git-ignored, never on GitHub). Fill it in first (Part D), because each publish copies it to the server.

---

## Part D: server settings (developer, before publishing)

Open **`src/Certificates.Web/appsettings.Production.json`** in Visual Studio (same idea as the complaints portal's
file) and replace every `CHANGE-ME`. The Mail values (Tenant ID, Client ID, Client Secret) are the same as the
`ALRAYAH` part of the complaints portal's `appsettings.Production.json`. It looks like this:

```json
{
  "ConnectionStrings": {
    "Certificates": "Server=SQL-SERVER,PORT;Database=TrainingCertificates;User ID=devsqluser;Password=THE-PASSWORD;TrustServerCertificate=True;MultipleActiveResultSets=False"
  },
  "Certificates": {
    "PublicBaseUrl": "https://training.rds.qa"
  },
  "Mail": {
    "Mode": "Graph",
    "Sender": "noreply@alrayahdrivingschool.qa",
    "DisplayName": "Al Rayah Driving School",
    "TenantId": "THE-TENANT-ID",
    "ClientId": "THE-CLIENT-ID",
    "ClientSecret": "THE-CLIENT-SECRET",
    "ContactText": ""
  },
  "Seed": {
    "AdminUserName": "admin",
    "AdminDisplayName": "Administrator",
    "AdminPassword": "A-STRONG-TEMPORARY-PASSWORD"
  }
}
```

| Setting | What to put |
|---|---|
| `ConnectionStrings:Certificates` | SQL Server address (`server,port` if not 1433), database name, the SQL login from Part A and its password |
| `Certificates:PublicBaseUrl` | The portal's public address, **https, no slash at the end**. Every QR code points here, so set it **before printing real certificates** and don't change it afterwards |
| `Mail:*` | Certificate emails, sent from the no-reply mailbox through **Microsoft 365, the same way as the complaints portal**: the same kind of app registration (Tenant ID, Client ID, Client Secret, with the *Mail.Send* application permission allowed for this mailbox). The complaints portal's AlRayah values can be reused. `ContactText` is an optional line at the bottom of every email (e.g. a phone number). Set `Mode` to `Off` to turn email off |
| `Seed:*` | The first admin login. Used only once, when the portal starts with no users. Password at least 8 characters |

This file holds passwords: it is git-ignored, so it stays on your PC and the server. Don't send it by email or chat.
If the file is lost on the PC, `appsettings.Production.json.example` shows what goes in it.

---

## Part E: first start and check

1. Open the portal address in a browser. On the first start the portal checks the tables, adds the
   *Defensive Driving Course (Motorcycle)* certificate type and creates the admin from the `Seed` settings.
2. Sign in with the `Seed` admin.
3. Click your name (top right) and **change the password**.
4. **Remove the `AdminPassword` line** from `appsettings.Production.json` in the project (and on the server).
   It isn't needed again.
5. **Numbering**: if the numbers should continue from paper certificates (for example the last one was
   RDSC000025), set the next number to 26 now, before issuing anything.
6. **Users > Add user**: create the staff logins (tick *Admin* only for people who manage users and types).
7. **Test the QR code**: issue a test certificate, open it, and scan the QR code with a phone **on mobile data**
   (not the office Wi-Fi). It must open the portal's *Valid certificate* page. Then cancel the test certificate
   (admin, on the certificate page) and scan again: it must say *Certificate cancelled*.
   The number used by the test is not reused; set **Numbering** again afterwards if needed.
8. **Test email**: on a certificate, *Send by email* to your own address. Within a minute the **Emails** page
   shows *Sent*, the email arrives from the no-reply address, and its button opens the certificate.
   If it shows *Failed*, the reason is next to it (usually the Microsoft 365 app settings or permission).

**About sending many emails:** Microsoft 365 lets one mailbox send about 30 emails a minute and 10,000 a day.
The portal sends in the background at 25 a minute (`Mail:MessagesPerMinute`), so 1,000 separate emails take
about 40 minutes; staff can close the page meanwhile. A whole batch sent to **one** address is a single email.
For the email links to work, the `/c/...` pages must be reachable from the internet, like `/verify/...`.

**Installing as an app (PWA):** staff can install the portal on a PC or phone from the **Install app** button
(top bar, or under the sign-in form), or the browser's own install icon in the address bar (Edge / Chrome; on iPhone:
Share > Add to Home Screen). Browsers only allow this over **https** (the binding in Part B), so it works on the
live address but not on plain http. The app keeps only styles, scripts, icons and fonts on the device; certificate
pages always come from the server, and without a connection a "No connection" page is shown.

---

## Updating to a new version later

1. Publish again (Part C) and copy the files over the old ones. The publish brings your project's
   `appsettings.Production.json` too, so keep it up to date there (a change made only on the server is replaced).
2. The portal applies any database changes by itself on start (Part A's table-change right).
3. To update without users seeing errors, IIS can be stopped briefly, or put an `app_offline.htm` file in the
   folder while copying (Web Deploy does this automatically).

---

## If something goes wrong

| Problem | Likely cause / fix |
|---|---|
| *HTTP Error 500.19 / 500.31* | Hosting Bundle missing: Part B step 1, then `iisreset` |
| *HTTP Error 500.30* (app failed to start) | Usually the connection string or SQL permissions. To see the real error: in `web.config` set `stdoutLogEnabled="true"`, create a `logs` folder, give the app pool write access to it, open the site, read the newest file in `logs`. Set it back to `false` afterwards |
| Error about time zone `Asia/Qatar` | Older Windows Server: add `"TimeZone": "Arab Standard Time"` inside the `Certificates` section |
| QR code opens a wrong or local address | `PublicBaseUrl` missing or wrong (Part D). Reprinting the certificate gives it the corrected QR code |
| QR code works in the office but not on a phone's mobile data | The site isn't reachable from the internet (DNS, firewall or binding) |
| Users signed out after every pool restart | *Load User Profile* is not True on the application pool (Part B step 3) |
| No users and can't sign in | `Seed` settings were missing on the first start: add them and restart the application pool |

Staff PCs need internet access for the certificate fonts and the **Download PDF** button. Database backups:
include the `Certificates` database in the server's normal SQL backup plan.
