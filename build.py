"""Compatibility entry point. build.cjs is the only client assembler."""
import pathlib
import subprocess
import sys

args = sys.argv[1:]
if args not in ([], ["debug"], ["--debug"]):
    raise SystemExit("Usage: python build.py [debug]")
raise SystemExit(subprocess.call(["node", str(pathlib.Path(__file__).with_name("build.cjs"))] + (["--debug"] if args else [])))
