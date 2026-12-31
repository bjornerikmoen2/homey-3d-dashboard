# Homey 3D dashboard

A 3D house as a control map for [Homey](https://homey.app): floors, rooms, lamps that glow when they are on, temperatures, open doors and windows, and electricity. For phones and a wall tablet, on the home network.

![The ground floor of the example house at night, with the lamps that are on](docs/example.png)

**It starts with an example house and made-up devices,** and the page says so at the top. Add a Homey, and it shows the real ones. It can switch lights, start the flows you choose, and show who is home and Homey's messages. Everything else is only shown.

The page is plain JavaScript and WebGL, and the server is ASP.NET Core. No packages, no build step for the page, and it loads nothing from the internet.

## Start it

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download). In this folder:

```powershell
dotnet run -c Release --no-launch-profile --project server --urls http://localhost:8092
```

Open http://localhost:8092 on the same machine.

## Add a Homey

**Homey Pro from 2023 or newer:** make an API key that may view devices, zones, energy, system, flows, users and notifications, control devices, and start flows. What the key may not see or do is left out; without "control" the lights are shown but can't be switched. Others with such a program found that changes come at once only when the key may read system too. The program asks for a name, the address and the key. The key is not shown while you type it.

```powershell
dotnet run -c Release --no-launch-profile --project server -- add
```

It tries the key first, says how many devices it found, and warns when the key may do more than the dashboard needs. Then it saves the key in `.house-dashboard/homeys.json` in your user folder, outside the project. Never copy that file into the project, a note or a chat. Add several Homeys by running it again with another name. The page shows them as one home, with their power added together.

**Homey Pro from 2016 to 2019:** it has no API keys, so you sign in with your Homey account instead. This has only been tried against the stand-in in the tests. First make an API client at https://tools.developer.homey.app/api/clients, with `http://localhost:8093/homey` as the callback (redirect) address and only reading of devices and zones. Then:

```powershell
dotnet run -c Release --no-launch-profile --project server -- login
```

It asks for a name, the client ID and the client secret, and opens Homey's own sign-in page in your browser. Choose the right Homey there. The program never sees your password. The sign-in is saved in the same file as the keys, and is renewed by itself. That needs the internet now and then; in between, and after a restart, the server talks to Homey at home only. The renewed sign-in must be saved each time, so an older Homey can't be used with the Docker set-up below, where the program may only read the key.

To take a Homey away, delete its API key in Homey (or the API client), and its lines in `homeys.json`.

## Your own house

Two files in `.house-dashboard` in your user folder, beside the keys:

- `house.glb`: the shapes, rooms and doors. [HOUSE.md](HOUSE.md) says how to make it, with a script or in a 3D program.
- `layout.json`: which Homey zone is which room, where a device stands, which door a sensor belongs to, and which thermometer is outside, in the same form as `server/pretend/layout.json`. A part that isn't needed can be left out.

Both are read when the program starts. Until `house.glb` is there, the example house is shown. This lists all zones and devices, to work out what belongs where:

```powershell
dotnet run -c Release --no-launch-profile --project server -- list
```

They say how you live, so keep them out of a public project. `.gitignore` leaves files with these names out.

## On a home server

With Docker, home network only, and no PIN: everybody at home who opens the page can switch the lights. Directly on port 8092, or with https through a reverse proxy. Only that proxy is believed about who is asking.

1. Copy `deploy/deploy.env.example` to `.house-dashboard/deploy.env` in your user folder and fill in the server.
2. On the server, make `.env` in the folder you chose, with `ALLOW` (your home network) and `HOSTS` (the name the page is opened by). `deploy/docker-compose.yml` expects a Docker network called `proxy`; take that away if you have no proxy.
3. Then, in Git Bash or on Linux, in this folder:

| Command | What it does |
|---|---|
| `bash deploy/deploy.sh look` | Lists what would be sent. Doesn't touch the server |
| `bash deploy/deploy.sh send` | Copies it and builds it there. What runs goes on as it was. If it can't be built, nothing is changed |
| `bash deploy/deploy.sh start` | Starts it with the new version, and says so if that didn't work |
| `bash deploy/deploy.sh back` | Puts the version before the last `send` back |

The key never travels with this. Its owner enters it on the server, once, with `add-homey.sh` there, which also starts the dashboard. A key that may do more than the dashboard needs is only saved when they answer yes. It is then in `key/`, readable for the container's user only.

## Flows, who is home, and messages

On the page "Home". A flow gets a button when it lies in a folder called "Dashboard" in Homey, or in a folder inside that one, and can be started by hand. The program refuses to start any other flow. So mind what you put there: everybody at home who opens the page can start it. A new message is also shown for twelve seconds, whatever is on the screen.

## What may be switched

The same for the made-up home and a real Homey. A Homey key can't be limited to lights, so this program is what holds the rest back.

- Lights: on, off and dim.
- Sockets, fans, TVs, speakers and media players: only those named in `allow` in the layout file. They aren't counted as lights, and "Turn off 3 lights" leaves them alone. A lamp on a socket is a light when Homey says so, or when the layout file says `"lamp": true` about it.
- Vacuum cleaners: only those named in `allow`. They get an icon on the house and in the list, and a press on it opens a menu with the buttons that they have in Homey, such as "Start cleaning" and "Dock". A button on anything else is never shown or pressed: it could be one that opens a door.
- Everything else, such as locks, alarms, garage doors, heating and ovens, can only be looked at. The server refuses, whatever the page asks for. Naming such a device in `allow` does not open it.

## Settings (environment variables)

| Name | Meaning |
|---|---|
| `ALLOW` | Networks that may open the page, such as `192.0.2.0/24`. Empty: only this machine |
| `HOSTS` | Names the page may be opened by, besides `localhost` and plain addresses |
| `PROXY` | The name of a reverse proxy in front. Its word is taken for who is asking (`X-Real-IP`), nobody else's |
| `HOUSE` | Another house file |
| `LAYOUT` | Another layout file |
| `HOMEYS` | Another file with Homeys and keys |
| `PRETEND=1` | The example, even when a Homey is added. `PRETEND=<folder>`: a made-up home of your own, with `home.json`, `layout.json` and `house.glb` |
| `STILL=1` | Made-up devices, and nothing changes by itself, for tests and pictures |

## How it fits together

| Where | What |
|---|---|
| `server/Home.cs` | What a home must be able to do: list, follow changes, set, press. The made-up home and the real Homey sit behind this same interface |
| `server/Homey.cs`, `server/HomeyLive.cs` | A real Homey over the home network: reading, and live changes. Without live changes it asks every 10 seconds |
| `server/Access.cs`, `server/Account.cs` | The way into a Homey: an API key, or a sign-in for an older one |
| `server/Keys.cs`, `server/Login.cs` | `add`, `list` and `login` |
| `server/Pretend.cs`, `server/pretend/` | The made-up home, and the example house it is in |
| `server/Layout.cs` | Which zone is which room, and what may be switched |
| `server/House.cs` | Keeps the latest state, sends changes to open pages, reconnects, checks every request to switch something |
| `server/Program.cs` | The web server and who may reach it |
| `server/wwwroot/` | The page: `house.js` reads the house file, `scene.js` draws it, `light.js` works out where the light falls, `app.js` is the rest |
| `tools/house_glb.py`, `tools/make_example.py` | Write a house file, and the example |
| `server/Dockerfile`, `deploy/` | For a home server: how it is built, started and sent there |

The page never talks to Homey. It talks to this server, and only the server holds what opens Homey. That is only ever sent to an address on a home network, except for the sign-in of an older Homey, which goes to Athom, who make Homey.

## Tests and pictures

Needs Node 22 or newer, and Edge or Chrome on Windows, which stays invisible. Build first:

```powershell
dotnet build server -c Release
```
```powershell
node tools/test.mjs
```
```powershell
bash deploy/test.sh
```
```powershell
node tools/pictures.mjs pictures
```

The first takes about 30 seconds: who may open the page and what may be switched (`rules`), the same behind a reverse proxy (`proxy`), house files, good and bad (`house`), flows, people and messages (`more`), a phone in use (`phone`), ten screen sizes (`sizes`), doors and windows (`doors`), a lost connection (`lost`), a made-up home of one's own (`own`), and the Homey connection against a stand-in, `tools/homey.mjs`, for a new Homey (`homey`), switching its lights (`lights`), a vacuum cleaner and its buttons (`vacuum`), and an older one (`older`). The tests never touch a real Homey. Only some of them: `node tools/test.mjs <folder for pictures> phone,rules`. The second tries `deploy.sh` without a server, with stand-ins for `ssh` and `docker`, in Git Bash or on Linux.

## Not made yet

- Today's use and prices from a real Homey: only the power right now is read, until a real one has shown what its answers look like.
- Vacuum cleaners that have no buttons in Homey, only a state to choose: what they are doing is shown, but they can't be started from the page.
- Moving a device to its right place on the page.
- History, cameras, weather, printer.

## Licence

[MIT](LICENSE)
