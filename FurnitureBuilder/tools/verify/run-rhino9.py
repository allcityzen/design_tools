#!/usr/bin/env python3
"""Runs a verify script in Rhino 9 through its built-in MCP server (MCPStart; run_csharp).

Each script runs in a new headless document (inches, tolerance 0.001), disposed afterwards, so the document open in
Rhino is never touched. Output goes to $TMPDIR/furniture-verify-<name>.out and is printed.

    python3 tools/verify/run-rhino9.py all-kinds
    RHINO9_MCP=http://localhost:1999/ python3 tools/verify/run-rhino9.py all-kinds
"""
import json
import os
import sys
import tempfile
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
OUT_DIR = tempfile.gettempdir()


def find_url() -> str:
    if os.environ.get("RHINO9_MCP"):
        return os.environ["RHINO9_MCP"]
    hello = {"jsonrpc": "2.0", "id": 0, "method": "initialize",
             "params": {"protocolVersion": "2025-03-26", "capabilities": {}, "clientInfo": {"name": "furniture-verify", "version": "1"}}}
    for port in [1999] + list(range(10500, 10511)):
        url = f"http://localhost:{port}/"
        try:
            req = urllib.request.Request(url, data=json.dumps(hello).encode(),
                                         headers={"Content-Type": "application/json", "Accept": "application/json, text/event-stream"})
            if json.loads(urllib.request.urlopen(req, timeout=3).read().decode())["result"]["serverInfo"]["name"] == "rhino-mcp":
                return url
        except Exception:
            pass
    sys.exit("No Rhino 9 MCP server found: run MCPStart in Rhino 9.")


PROLOGUE = """using Rhino;
using Rhino.Geometry;
using Rhino.DocObjects;
using Rhino.Commands;
using System.Collections.Generic;
using System.Linq;
var output = new System.Text.StringBuilder();
var runnerOut = @"%(out)s";
output.AppendLine("=== %(name)s.cs (Rhino " + RhinoApp.Version + ")");
var doc = RhinoDoc.CreateHeadless(null);
doc.AdjustModelUnitSystem(UnitSystem.Inches, false);
doc.ModelAbsoluteTolerance = 0.001;
try
{
"""

EPILOGUE = """
}
catch (Exception e) { output.AppendLine("LOADER ERROR: " + e); }
finally
{
    doc.Dispose();
    System.IO.File.WriteAllText(runnerOut, output.ToString());
}
Console.WriteLine("written " + runnerOut);
"""


def run(name: str) -> str:
    out = os.path.join(OUT_DIR, f"furniture-verify-{name}.out")
    if os.path.exists(out):
        os.remove(out)
    with open(os.path.join(HERE, name + ".cs"), encoding="utf-8") as f:
        script = PROLOGUE % {"out": out, "name": name} + f.read() + EPILOGUE
    payload = {"jsonrpc": "2.0", "id": 1, "method": "tools/call",
               "params": {"name": "run_csharp", "arguments": {"script": script}}}
    req = urllib.request.Request(find_url(), data=json.dumps(payload).encode(),
                                 headers={"Content-Type": "application/json", "Accept": "application/json, text/event-stream"})
    reply = json.loads(urllib.request.urlopen(req, timeout=3600).read().decode())
    if os.path.exists(out):
        with open(out, encoding="utf-8") as f:
            return f.read()
    return f"=== {name}.cs\nno output file; server reply:\n" + json.dumps(reply, indent=1)[:6000]


if __name__ == "__main__":
    for n in sys.argv[1:] or ["all-kinds"]:
        print(run(n), flush=True)
