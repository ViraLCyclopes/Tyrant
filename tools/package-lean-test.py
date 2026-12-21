"""Build a private, opt-in framework test ZIP. No signing, tagging, publishing or game writes."""
import argparse
import hashlib
import io
import os
from pathlib import Path
import re
import subprocess
from zipfile import ZipFile, ZIP_DEFLATED

ROOT = Path(__file__).resolve().parents[1]
FRAMEWORK = Path("game/Tyrant.Framework")
CORE = Path("game/Tyrant.Framework.Core")
PROJECT = FRAMEWORK / "Tyrant.Framework.csproj"
BIN = FRAMEWORK / "bin/Release/net472"
FLAG = "UserData/Tyrant/lean-textures.flag"
DLLS = ("Mods/Tyrant.Framework.dll", "UserLibs/Tyrant.Framework.Core.dll")


def text(value):
    return value.strip().replace("\n", "\r\n").encode("utf-8") + b"\r\n"


def archive(files):
    buffer = io.BytesIO()
    with ZipFile(buffer, "w", compression=ZIP_DEFLATED) as package:
        for name, data in files.items():
            package.writestr(name, data)
    with ZipFile(buffer) as check:
        if set(check.namelist()) != set(files) or any(check.read(n) != b for n, b in files.items()):
            raise ValueError("Archive verification failed")
    return buffer.getvalue()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--no-restore", action="store_true", help="Use previously restored .NET dependencies")
    args = parser.parse_args()
    os.chdir(ROOT)
    cmd = ["dotnet", "build", str(PROJECT), "-c", "Release", "-m:1"]
    if args.no_restore:
        cmd.append("--no-restore")
    subprocess.run(cmd, check=True)
    version = re.search(r'public const string Version = "([^"]+)"', (CORE / "ModManifest.cs").read_text(encoding="utf-8"))[1]
    binaries = {name: (BIN / Path(name).name).read_bytes() for name in DLLS}
    if "lean-textures.flag".encode("utf-16le") not in binaries[DLLS[0]] or b"TemplateTexturePlan" not in binaries[DLLS[1]]:
        raise ValueError("Build does not contain the expected trial")
    build = version + "-" + hashlib.sha256(b"".join(binaries.values())).hexdigest()[:10]
    notices = {name: Path(name).read_bytes() for name in ["LICENSE", "NOTICE", "TERMS.md"]}
    source = dict(notices)
    for path in [Path("Directory.Build.props"), Path("global.json"), Path("nuget.config"), Path("tools/package-lean-test.py")]:
        source[path.as_posix()] = path.read_bytes()
    for folder in (FRAMEWORK, CORE):
        for path in sorted(folder.rglob("*")):
            if path.suffix in (".cs", ".csproj") and not {"bin", "obj"}.intersection(path.parts):
                source[path.as_posix()] = path.read_bytes()
    source["BUILD.txt"] = text(f"""
Lean Textures test {build}, based on Tyrant.
With the .NET 10 SDK, run dotnet build game/Tyrant.Framework/Tyrant.Framework.csproj -c Release
from the extracted source directory. The two DLLs are in game/Tyrant.Framework/bin/Release/net472.
With Python 3.10 or later, python tools/package-lean-test.py rebuilds the test package.
The build identifier depends on the resulting binaries.
""")
    files = {"READ ME FIRST.txt": text(f"""
Lean Textures | Performance test {build}
Based on Tyrant Framework {version} for Prehistoric Kingdom
https://github.com/ViraLCyclopes/Tyrant

This is an experimental framework for Windows players with working Tyrant {version}
and MelonLoader. It changes how added skins request template textures. It also
includes rig, model-cache and species registration changes. Use a copy of your
park. Keep your current mods, Studio and MelonLoader versions for both runs.

INSTALL
1. Close PK. Extract this ZIP to a separate folder outside the game.
2. In Steam, open Prehistoric Kingdom > Manage > Browse local files.
3. Back up the following two files outside the game folder.
   Mods/Tyrant.Framework.dll
   UserLibs/Tyrant.Framework.Core.dll
4. Copy the three folders inside "Game files" into the folder containing
   Prehistoric Kingdom.exe. Merge folders and replace only the two DLLs.
   Leave your mod folders and settings in place. Do not copy the source ZIP.
5. If Studio offers to update the framework, skip that during this test.
   The compatibility version stays {version}. Use the build ID above in reports.

COMPARE OFF AND ON
1. OFF. Move UserData/Tyrant/lean-textures.flag outside the game. Start PK.
2. Load the same park, view and graphics settings for each run. Wait 60 seconds.
   Record FPS and dedicated GPU memory. Open the Nursery, switch between the
   same modded species, then close it. Record any first-preview delay. After
   70 seconds back in the park record FPS and GPU memory again. Close PK.
   Save a copy of MelonLoader/Latest.log before starting the next run.
3. ON. Put the flag back in UserData/Tyrant and restart PK. Repeat step 2.
   Confirm "Lean textures enabled" in MelonLoader/Latest.log. Look for
   "distinct required template keys" on the tested skins. This count measures
   texture references. It does not measure memory saved.
4. Check both sexes, babies and adults, mutation sliders, fur, rapid switching,
   and a return to vanilla skins. Report missing textures or changed colours.
   Use Feedback.txt and include relevant log lines after removing private paths.
   If the game crashes or visuals break, stop the trial and restore your files.

RESTORE
Close PK. Remove UserData/Tyrant/lean-textures.flag and copy both backed-up
DLLs back to their original locations. Removing just the flag turns off the
texture experiment but keeps the other framework changes.
"""), "Feedback.txt": text(f"""
Lean Textures test {build}
PK build / MelonLoader version:
CPU / GPU / VRAM / RAM:
Resolution / texture quality / fur setting / FPS cap:
Mods enabled and number of species successfully added:
Park animal count / species and skins previewed:
OFF  - park FPS and VRAM before / after previews:
ON   - park FPS and VRAM before / after previews:
First preview delay or stutter in each run:
Visual differences, crashes or reproduction steps:
Relevant log lines, including the texture-key counts:
"""), "Source.zip": archive(source), **notices}
    files.update({"Game files/" + name: data for name, data in binaries.items()})
    files["Game files/" + FLAG] = text(f"Lean Textures test {build}. Move this file outside the game and restart to disable.")
    output = ROOT / "release" / f"Lean-Textures-Test-{build}.zip"
    output.parent.mkdir(exist_ok=True)
    output.write_bytes(archive(files))
    print(output)


if __name__ == "__main__":
    main()
