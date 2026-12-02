CCS web app
===========

No installation needed (no Docker, Node or .NET).

1. Edit ccs-server.json: set "root" to the project share, e.g. "\\\\fileserver\\Projects"
   (JSON needs every backslash doubled) or a mapped drive like "P:\\Projects".
2. Double-click ccs-server.exe. The browser opens http://127.0.0.1:8080/.
   Close the console window to stop.

Run it for the whole office (one PC/server):
   set "host": "0.0.0.0" in ccs-server.json, allow the port in Windows Firewall,
   and colleagues open http://<that-pc-name>:8080/ in their browser.
   The account running ccs-server.exe needs read/write access to the share.

Command line (overrides the file):  ccs-server.exe --root P:\Projects --host 0.0.0.0 --port 8080
Help:                                ccs-server.exe --help
