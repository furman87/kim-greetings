# A video for Kim

A phone-friendly ASP.NET Core Razor Pages site for collecting short greetings. Each clip stays on the server’s disk. SQLite records the sender’s exact name, when the upload completed in UTC, the original filename, the stored filename, and the file size. The site accepts MP4, MOV, and M4V clips with a configurable limit of 250 MB per video by default.

## Run locally

Install the .NET 10 SDK, then run this from the project directory.

```powershell
dotnet run --urls http://127.0.0.1:8147
```

Open [the local site](http://127.0.0.1:8147). Local submissions are saved in the ignored `data` directory. A local run accepts uploads without an invitation code by default.

For a local run without Docker Compose, set `$env:Greeting__MaxUploadMb = '500'` before running `dotnet run` to try a 500 MB limit.

## Edit the introduction and sample greeting

The app creates two editable text files in its data directory. Locally that’s `data/`. On the server, look in the directory set as `DATA_DIR` in `.env` (`/var/lib/kim-greetings` by default).

- `intro.txt` contains the paragraph below the main title.
- `starting-point.txt` uses the first line for the heading and the lines below it for the sample script.

Save the file and refresh the page to see the change. The app preserves your edits across restarts and deployments.

## View received videos

To enable the admin page on the server, generate a password with `openssl rand -hex 24` and put it in the project's existing `.env` file as `ADMIN_PASSWORD`. Use a separate password from `INVITE_CODE`. After updating the project source, run `docker compose up -d --build` from `/opt/kim-greetings` and open [the admin page](https://kim.fu87.app/admin).

The admin page lists the newest submissions first, with the sender, original filename, upload time, and size. You can watch or download a clip from the list. Upload times display in the browser’s local time zone, with UTC also available on the timestamp. Leaving `ADMIN_PASSWORD` empty disables the admin page.

Choose **Delete** next to a video to review its sender and filename. Type `DELETE` in all caps and select **Delete video** to permanently remove the file and its submission.

To try it locally, set the password before starting the app.

```powershell
$env:Greeting__AdminPassword = Read-Host 'Local admin password' -MaskInput
dotnet run --urls http://127.0.0.1:8147
```

Then open [the local admin page](http://127.0.0.1:8147/admin).

## Configure the app in .env

Use [.env.example](.env.example) as a template for a new deployment. For an existing deployment, edit your current `.env` file.

| Setting | Example | What it controls |
|---|---|---|
| `HOST_PORT` | `8147` | Loopback port the Nginx `proxy_pass` points to. |
| `DATA_DIR` | `/var/lib/kim-greetings` | Absolute path on the server for uploads, SQLite, and editable text. |
| `RECIPIENT_NAME` | `Kim` | Name in the site title and newly generated default greeting text. |
| `MAX_UPLOAD_MB` | `250` | Maximum size of a single video. Use a positive whole number. The app counts 1 MB as 1,048,576 bytes. |
| `ACCEPT_UPLOADS` | `true` | Set to `false` to close submissions. |
| `DEADLINE_TEXT` | `"Sunday, December 13, 2026"` | Optional date shown on the page. Close submissions with `ACCEPT_UPLOADS` when ready. |
| `INVITE_CODE` | A value generated with `openssl rand -hex 24` | Enables invitation-only uploads. A blank value allows anyone with the site address to upload. |
| `ADMIN_PASSWORD` | A separate value generated with `openssl rand -hex 24` | Enables sign-in at `/admin`. A blank value disables the admin page. |

If you change the recipient name for an existing deployment, update references to the original name in `intro.txt` and `starting-point.txt`.

### Change the upload limit

For a 500 MB limit, add or update this line in `.env`.

```dotenv
MAX_UPLOAD_MB=500
```

After deploying this version, run `docker compose up -d` from the project directory whenever you change the value. Refresh the upload page to see the new limit.

For existing deployments using the older Nginx configuration, make a one-time change in the HTTPS server block for `kim.fu87.app`. Inside the `location /` that proxies to the app, add or replace the following directive. This lets the app enforce the limit from `.env`. [Nginx directive reference](https://nginx.org/en/docs/http/ngx_http_core_module.html#client_max_body_size)

```nginx
client_max_body_size 0;
```

Validate the configuration and reload Nginx.

```bash
sudo nginx -t && sudo systemctl reload nginx
```

## Deploy to kim.fu87.app

These commands assume Docker Compose, Nginx, and Certbot are installed on Ubuntu. The application uses .NET 10 and Dapper with SQLite. Docker starts a single application container.

1. Put the source in a GitHub repository and clone it to the server. Replace `OWNER/REPO` with the repository you created.

   ```bash
   sudo mkdir -p /opt/kim-greetings
   sudo chown "$USER":"$USER" /opt/kim-greetings
   git clone git@github.com:OWNER/REPO.git /opt/kim-greetings
   cd /opt/kim-greetings
   ```

2. Check that port 8147 is available. If the command lists a listener, use a different free port in both `.env` and the Nginx server block.

   ```bash
   sudo ss -ltn 'sport = :8147'
   cp .env.example .env
   chmod 600 .env
   openssl rand -hex 24
   nano .env
   ```

   Paste the generated code as `INVITE_CODE`. To enable the admin page, generate a separate value for `ADMIN_PASSWORD`. Set `DATA_DIR` to a dedicated private directory on the storage volume you want to use. See [the .env settings](#configure-the-app-in-env) for the upload limit, deadline text, and other options.

3. Create the data directory and start the container. If you changed `DATA_DIR`, substitute your path in the first command.

   ```bash
   sudo install -d -m 0700 -o 1654 -g 1654 /var/lib/kim-greetings
   docker compose config --quiet
   docker compose up -d --build
   docker compose ps
   ```

4. Point DNS for `kim.fu87.app` to the Ubuntu server and install this site’s Nginx configuration. If the site already has an Nginx configuration, review it before installing this block.

   ```bash
   sudo cp -n deploy/nginx/kim.fu87.app.conf /etc/nginx/sites-available/kim.fu87.app
   sudo ln -s /etc/nginx/sites-available/kim.fu87.app /etc/nginx/sites-enabled/kim.fu87.app
   sudo nginx -t
   sudo systemctl reload nginx
   sudo certbot --nginx -d kim.fu87.app --redirect
   ```

5. Open `https://kim.fu87.app/?invite=YOUR_CODE` on a phone. Upload a short test clip and check that it appears in the server’s `uploads` directory. Share that full invitation URL with friends. With an invitation code set, opening just the domain in a fresh browser returns a prompt to use the full link. If a CDN sits in front of Nginx, check its upload limit or configure the DNS record to connect directly to Nginx.

## Retrieve the clips

From the server, use the private directory configured as `DATA_DIR`. The files in `uploads` include a UTC timestamp and sender name in their filenames so you can identify them when you copy them for editing. The columns below show the complete attribution. If SQLite’s command-line tool is installed, run this with your chosen data path.

```bash
sudo sqlite3 -readonly -header -column /var/lib/kim-greetings/greetings.sqlite3 \
  'SELECT sender_name, received_at_utc, stored_filename, original_filename
   FROM uploads ORDER BY received_at_utc;'
```

When you’re done collecting clips, change `ACCEPT_UPLOADS=false` in `.env` and run `docker compose up -d`. To rotate the share link, change `INVITE_CODE` and run the same command. Back up the data directory with the app stopped if you need a consistent snapshot of the database and clips.

## Update and troubleshoot

```bash
cd /opt/kim-greetings
git pull --ff-only
docker compose up -d --build
docker compose ps
docker compose logs --tail=100 app
sudo nginx -t
```
