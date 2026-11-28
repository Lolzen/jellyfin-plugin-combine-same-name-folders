#!/usr/bin/env python3
"""Adds (or replaces) a version entry in manifest.json. Used by the release workflow."""

import argparse
import datetime
import json
import pathlib


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--manifest", default="manifest.json")
    parser.add_argument("--version", required=True, help="e.g. 1.0.0.0")
    parser.add_argument("--target-abi", required=True, help="e.g. 12.4.0.0")
    parser.add_argument("--url", required=True)
    parser.add_argument("--checksum", required=True, help="MD5 of the zip")
    parser.add_argument("--changelog", default="")
    args = parser.parse_args()

    path = pathlib.Path(args.manifest)
    manifest = json.loads(path.read_text(encoding="utf-8"))
    plugin = manifest[0]

    entry = {
        "version": args.version,
        "changelog": args.changelog,
        "targetAbi": args.target_abi,
        "sourceUrl": args.url,
        "checksum": args.checksum,
        "timestamp": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }

    versions = [v for v in plugin.get("versions", []) if v.get("version") != args.version]
    versions.insert(0, entry)
    versions.sort(key=lambda v: tuple(int(p) for p in v["version"].split(".")), reverse=True)
    plugin["versions"] = versions

    path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
