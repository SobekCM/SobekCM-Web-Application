# Running SobekCM 5.2 on Linux

This `linux` branch makes the SobekCM 5.2 web application, and the Builder, able to run on Linux as well as on Windows. The changes were carried back from SobekCM 6.0, which moved its own web servers from IIS on Windows to Linux in late 2026.

**Status, honestly:** everything here builds, and publishes for `linux-x64`, from Windows. It has **not** been run on a real Linux server. Expect a few rough edges the first time. They will most likely be file paths or file name case (see below). The site's own error log (`temp/exceptions.txt`) is the first place to look.

Everything still runs on Windows exactly as before, so this branch is safe to build from either way.

---

## 1. What changed in this branch

| Area | Before ( Windows only ) | Now |
|---|---|---|
| **Paths in code** | about 400 string literals built paths with `\` | built with `/`, which Windows accepts too. Folder settings may end in either separator. |
| **Item folders from the database** | `File_Location` values like `AA\00\00\82\75` | turned into `AA/00/00/82/75` when read (`Web_Info`) |
| **Data Protection keys** ( protect sign-in and session cookies ) | always DPAPI, which is Windows only | a certificate when `DataProtection:CertificatePath` is set ( **required on Linux** ). Otherwise DPAPI on Windows, as before. |
| **Hosting** | IIS only | also Kestrel behind nginx as a **systemd** service ( `UseSystemd`, `Type=notify` ) |
| **Image sizes** | System.Drawing ( Windows only ) | read from the file's header ( `Image_Size`, in SobekCM_Tools ) |
| **Upload thumbnails / display JPEGs** | System.Drawing, which silently did nothing off Windows | **libvips** through NetVips ( `Page_Image_Derivatives` ). Its native library ships with the build for both systems. |
| **Tracking sheet barcodes** | Zen.Barcode GIFs ( Windows only ) | inline SVG ( `Code39_Barcode` ) |
| **File searches** ( `*.jpg` ) | case-insensitive only on Windows | case-insensitive everywhere ( `SobekCM_File_Utilities.Find_Files` ) |
| **Uploaded file names** | `C:\fakepath\x.jpg` kept whole on Linux | cut at either separator ( `PathTraversalGuard` ) |
| **Image server shared key** | `C:\SobekCM\Keys\...` | `/etc/sobekcm/keys/image-server-shared-key.txt` on Linux, unless `ImageServer:SharedKeyPath` says otherwise |
| **Builder JPEG2000s** | Kakadu only | Kakadu if installed, else **OpenJPEG** ( `<OpenJpeg_Executable>` ) |
| **"Application Server Network" setting** | a database copied from Windows names `D:\...` | on Linux, a Windows path there is ignored and the site uses its own folder |

Still Windows only, and harmless elsewhere:

- **Banner with the collection's name.** When a new collection is added without a banner, 5.2 draws its name onto a random banner image. On Linux the new collection gets `design/aggregations/default_banner.jpg` instead.
- **Z39.50 MARC lookups.** These use `Zoom.Net`, a Windows library.
- **`SecurityInfo`.** This is a diagnostic helper that reads the Windows registry.

---

## 2. What you need

- **.NET 10 ASP.NET Core runtime** ( `aspnetcore-runtime-10.0` from Microsoft's package feed ).
- **nginx**, or any reverse proxy, for HTTPS and for serving the item content files.
- **SQL Server**, reachable from the Linux machine. It can stay on Windows, or run as SQL Server for Linux. Use **SQL authentication** in the connection string ( `User ID=...;Password=...` ). `Integrated Security` needs Kerberos set up on Linux.
- **Solr**, as before; nothing changes there.
- An **ext4** file system for the site and content folders, if you use case-folding ( recommended, see section 3 ).
- **PowerShell 7** ( `pwsh` ), only to run the case-check script on Linux. You can also run it on Windows before copying.

---

## 3. File name case: the one real difference

Windows ignores the case of file names, and Linux does not. A site that has run on Windows for years will have links and settings that name files in a different case than the files on disk ( `Banner.JPG` against `banner.jpg`, `aggregations/UFDC/` against `aggregations/ufdc/` ). Item METS files can also name page images differently from the files themselves. On Linux each of those becomes a missing image or a missing page.

There are two ways to deal with it.

### Option A ( recommended ): make the folders case-insensitive

Since Linux 5.2, ext4 can ignore case per folder ( "casefold" ). Put the **whole site folder** and the **item content folder** inside a case-folded folder, and Linux treats names there as Windows does. This needs no renaming and no code changes, and it covers item files too.

```bash
# The file system must have the casefold feature ( new ones: mkfs.ext4 -O casefold ... ;
# an existing, UNMOUNTED one: tune2fs -O casefold /dev/sdX1 )
sudo tune2fs -l /dev/sdX1 | grep -i features     # look for "casefold"

# Turn case-folding on for EMPTY folders ( it can't be turned on once a folder has files in it );
# folders made inside them inherit it
sudo mkdir -p /srv/sobekcm/site /srv/sobekcm/content
sudo chattr +F /srv/sobekcm/site /srv/sobekcm/content
lsattr -d /srv/sobekcm/site                       # shows the F flag
```

A case-folded folder can't hold two names that differ only by case, such as `Logo.png` and `logo.png`. Copying such a pair in fails on the second one. **Find those pairs first** with the script below, while the files are still on Windows, and delete or rename one of each pair.

### Option B: rename to lower case

Without case-folding, the site's own files need names in the exact case the code and settings ask for. The script can rename the `design`, `data` and `mySobek` files to lower case. This is only partial in 5.2, though. SobekCM 6.0 also changed its code to always ask for lower-case names, and 5.2's code still asks with whatever case is stored ( a collection's code, a skin's stylesheet name, files named in a collection's XML ). Use Option A if you can.

### The script: `Scripts/Rename-SiteFilesLowercase.ps1`

This script is ported from 6.0's `Rename-LibraryFilesLowercase.ps1` and adapted to 5.2's single-site folder. Without `-Apply` it changes nothing. It lists every pair of names that differ only by case, and counts what `-Apply` would rename ( add `-Verbose` to list those names ).

```powershell
# On the Windows server, BEFORE copying anything ( Windows PowerShell 5.1 is fine ):
.\Scripts\Rename-SiteFilesLowercase.ps1 -SiteFolder D:\Sites\mylibrary -ContentFolder D:\Content

# Same check on Linux, with PowerShell 7:
pwsh ./Scripts/Rename-SiteFilesLowercase.ps1 -SiteFolder /srv/sobekcm/site -ContentFolder /srv/sobekcm/content

# List each name -Apply would rename:
.\Scripts\Rename-SiteFilesLowercase.ps1 -SiteFolder D:\Sites\mylibrary -Verbose

# Option B only: rename design, data and mySobek names to lower case
.\Scripts\Rename-SiteFilesLowercase.ps1 -SiteFolder D:\Sites\mylibrary -Apply
```

What it looks at:

| Folder | Pairs that differ by case | Renamed with `-Apply` |
|---|---|---|
| `design\`, `data\`, `mySobek\` | listed | yes, deepest first |
| `mySobek\InProcess\...` ( files staged for new items ) | not checked | never ( only the `InProcess` folder name itself ) |
| the rest of the site ( `config`, `default`, `plugins`, ... ) | listed | never |
| `-ContentFolder` ( the items' files ) | listed | never: an item's files keep the names its METS gives them |

Running it again is harmless. On Windows, a name that differs only in case is renamed through a temporary name, since Windows won't always rename directly to the same name in another case. The content check walks every item folder, so on a large repository it takes a while.

---

## 4. Build and publish

On Windows ( or anywhere with the .NET 10 SDK ):

```bat
Scripts\build_release.bat -linux
```

This publishes to `C:\Staging\Web-Linux` instead of `C:\Staging\Web`, and copies in the blank `design` and `mySobek` folders as usual. To publish by hand:

```bash
dotnet publish Code/SobekCM/SobekCM.csproj -c Release -p:SobekPublishRuntime=linux-x64 -o out/web
```

A plain publish with no runtime is portable and runs on Linux too. The `linux-x64` one just leaves out the Windows native libraries. The output has a native `SobekCM` launcher and `libvips.so.42` beside `SobekCM.dll`.

Copy the published files into the site folder ( `/srv/sobekcm/site` ). Then bring across the live site's own folders from the Windows server: `design`, `data`, `mySobek`, `config/user` and `config/sobekcm.config` ( after the case check in section 3 ). `Web.config` is ignored on Linux; leave it or delete it.

---

## 5. Configure

### `appsettings.json` ( in the site folder )

```jsonc
{
  "Kestrel": { "Limits": { "MaxRequestBodySize": 2147483648 } },

  // nginx is the proxy on the same machine: trust its X-Forwarded-For / X-Forwarded-Proto.
  // Without this the site thinks every request is plain http, and with "Forward to Https" on
  // it redirects forever.
  "ForwardedHeaders": { "TrustedProxies": [ "127.0.0.1", "::1" ] },

  "DataProtection": {
    "CertificatePath": "/etc/sobekcm/dataprotection.pfx",
    "CertificatePassword": "set in the environment instead, see below"
    // "KeysFolder": "/var/lib/sobekcm/dataprotection-keys"   ( the default on Linux )
  },

  "ImageServer": { "SharedKeyPath": "/etc/sobekcm/keys/image-server-shared-key.txt" }
  // GCS:ServiceAccountJsonPath and any other C:\ paths: change to Linux paths
}
```

### Data Protection certificate ( once per server )

Without a certificate the site refuses to start on Linux. That is deliberate: otherwise the keys protecting everyone's sign-in would sit unprotected on disk. Any self-signed certificate will do, since it only encrypts the keys at rest:

```bash
sudo mkdir -p /etc/sobekcm /var/lib/sobekcm/dataprotection-keys
openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj "/CN=SobekCM Data Protection" \
    -keyout dp.key -out dp.crt
sudo openssl pkcs12 -export -inkey dp.key -in dp.crt -out /etc/sobekcm/dataprotection.pfx -passout pass:CHANGE-ME
rm dp.key dp.crt
sudo chown -R sobekcm:sobekcm /etc/sobekcm /var/lib/sobekcm
sudo chmod 640 /etc/sobekcm/dataprotection.pfx
```

- **Keep the certificate after it "expires".** Data Protection doesn't check its dates, and a new certificate can't read keys protected by the old one.
- **Don't copy the Windows keys folder across.** DPAPI-protected keys can't be read on Linux. Moving starts a new key ring, so everyone signed in is signed out once.

### `config/sobekcm.config`

Change the connection string to SQL authentication ( see section 2 ). Then change any `C:\` or `\\server\` paths in the file.

### Settings stored in the database

A database copied from Windows still holds Windows paths. Change these on **System Settings** ( the admin pages ), or directly in `SobekCM_Settings`:

| Setting | Example on Linux |
|---|---|
| Application Server Network | `/srv/sobekcm/site/` ( the site already falls back to its own folder if this is a Windows path ) |
| Image Server Network | `/srv/sobekcm/content/` |
| Web In Process Submission Location, Main Builder Input Folder, Archive DropBox, FDA Report DropBox, Builder IIS Logs Directory, MarcXML Feed Location, Static Pages Location ( whichever you use ) | Linux paths, ending in `/` |
| Builder incoming folders ( **Builder Folders** screen ) | Linux paths the Builder can reach |

---

## 6. systemd and nginx

`/etc/systemd/system/sobekcm.service`:

```ini
[Unit]
Description=SobekCM web site
After=network.target

[Service]
Type=notify
User=sobekcm
Group=sobekcm
WorkingDirectory=/srv/sobekcm/site
ExecStart=/usr/bin/dotnet /srv/sobekcm/site/SobekCM.dll
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:5000
Environment=DataProtection__CertificatePassword=CHANGE-ME
Restart=always
RestartSec=5
# Uploads and large METS saves can take a while
TimeoutStopSec=30

[Install]
WantedBy=multi-user.target
```

```bash
sudo useradd --system --home /srv/sobekcm --shell /usr/sbin/nologin sobekcm
sudo chown -R sobekcm:sobekcm /srv/sobekcm
sudo systemctl daemon-reload && sudo systemctl enable --now sobekcm
journalctl -u sobekcm -f
```

The site writes into its own folder ( `temp`, `design`, `data`, `mySobek/InProcess` ) and into the content folder, so the `sobekcm` account needs to own both.

nginx ( `/etc/nginx/sites-available/sobekcm` ). This covers what IIS's `Web.config` used to do, apart from the `.glsl` / `.unityweb` file types, which are now set in code:

```nginx
server {
    listen 443 ssl http2;
    server_name library.example.edu;
    # ssl_certificate / ssl_certificate_key ...

    # The 2 GB upload limit IIS had ( keep in step with Kestrel:Limits:MaxRequestBodySize )
    client_max_body_size 2g;
    proxy_read_timeout 300s;

    # Item files, which IIS served as a "content" virtual folder: match the Image URL setting
    location /content/ {
        alias /srv/sobekcm/content/;
        expires 10d;
    }

    location / {
        proxy_pass         http://127.0.0.1:5000;
        proxy_http_version 1.1;
        proxy_set_header   Host              $host;
        proxy_set_header   X-Forwarded-For   $proxy_add_x_forwarded_for;
        proxy_set_header   X-Forwarded-Proto $scheme;
        proxy_request_buffering off;
    }
}
server {
    listen 80;
    server_name library.example.edu;
    return 301 https://$host$request_uri;
}
```

The site serves its own static folders ( `default`, `design`, `data`, `plugins`, `mySobek`, ... ) from code, and never serves `config` or `appsettings*.json`. So nginx should only pass requests through, not point a `root` at the site folder.

---

## 7. JPEG2000 zoom viewer

5.2 serves zoomable JPEG2000s through **IIPImage**. On Windows that is `iipsrv.exe` as an IIS FastCGI handler, and the site's `iipimage/iipsrv.fcgi` is a Windows file. On Linux, install the packaged server and point nginx at it:

```bash
sudo apt install iipimage-server       # Debian / Ubuntu; built with OpenJPEG for JPEG2000
```

Run `iipsrv` as a FastCGI process listening on a local port ( for example with `spawn-fcgi -a 127.0.0.1 -p 9000 /usr/lib/iipimage-server/iipsrv.fcgi`, or a small systemd unit doing the same; the package itself is set up for Apache ), then:

```nginx
location /iipimage/iipsrv.fcgi {
    fastcgi_pass  127.0.0.1:9000;
    include       fastcgi_params;
}
```

Keep the **JPEG2000 Server** setting pointing at that address. If you use the separate `SobekCM_ImageServer` ( GCS staging ), publish it with `-r linux-x64` and change its `appsettings.json` paths: `SharedKeyPath`, `ScratchFolder`, `Jp2PullLogPath`, `GcsServiceAccountJsonPath`.

---

## 8. The Builder on Linux

```bash
dotnet publish "Code/SobekCM Builder/SobekCM Builder.csproj" -c Release -r linux-x64 --self-contained false -o out/builder
```

It already looks for Linux executable names ( `tesseract`, `soffice`, ... ). In its `config/sobekcm.config`, name the tools explicitly, since it can't search the Windows registry for them:

```xml
<Ghostscript_Executable>/usr/bin/gs</Ghostscript_Executable>
<Imagemagick_Executable>/usr/bin/magick</Imagemagick_Executable>   <!-- or /usr/bin/convert ( ImageMagick 6 ) -->
<Tesseract_Executable>/usr/bin/tesseract</Tesseract_Executable>
<LibreOffice_Executable>/usr/bin/soffice</LibreOffice_Executable>
<!-- New in this branch: JPEG2000s with OpenJPEG when Kakadu isn't installed
     ( Kakadu isn't freely available for Linux ). apt install libopenjp2-tools -->
<OpenJpeg_Executable>/usr/bin/opj_compress</OpenJpeg_Executable>
```

```bash
sudo apt install ghostscript imagemagick tesseract-ocr libreoffice-core libopenjp2-tools
```

OpenJPEG makes the same layers, resolutions, tiles and order as Kakadu, only more slowly. Things to change:

- **Incoming folders** ( Builder Folders screen ) must be paths the Builder machine can open. If the Builder runs on another machine, mount the web server's folders with NFS ( or SMB ).
- **The same user and group ids** must be used on both machines, so each side can write what the other made.
- **Running it.** The console Builder can run as a systemd service ( `Type=simple`, `Restart=always` ) or from a timer.

---

## 9. Checking it worked

1. `curl -I http://127.0.0.1:5000/health` returns `200`.
2. `journalctl -u sobekcm` shows no Data Protection or startup errors.
3. Browse a collection home page and an item. Missing banners or page images usually mean a file name case problem ( section 3 ).
4. Upload a TIFF through **Page Image Upload**. A display JPEG and a thumbnail should appear right away ( libvips ).
5. Open an item's tracking sheet. The barcodes are now SVG.
6. Check `temp/exceptions.txt` in the site folder for anything new.

If something fails only on Linux, the cause is almost always one of three things:

- a path or name in the database or a config file that still says `C:\`, `\\server\` or uses `\`;
- a file whose name differs in case from the link to it;
- a folder the `sobekcm` account can't write to.
