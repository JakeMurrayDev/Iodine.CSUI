"""Make isolated consumers from the package template. No repository build imports."""
import argparse
from pathlib import Path
import shutil
import subprocess
import xml.etree.ElementTree as ET
import zipfile

here = Path(__file__).resolve().parent
root = here.parents[1]


def check_feed(feed):
    for name in ("Iodine.CSUI.Core", "Iodine.CSUI", "Iodine.Headless.CSUI", "Iodine.CSUI.Testing"):
        package, = feed.glob(f"{name}.[0-9]*.nupkg")
        with zipfile.ZipFile(package) as archive:
            files = archive.namelist()
            metadata = ET.fromstring(archive.read(name + ".nuspec"))
            if metadata.find(".//{*}readme") is None:
                print("MISSING readme", name, flush=True)
            for tfm in ("net10.0", "net11.0"):
                for suffix in ("dll", "xml"):
                    path = f"lib/{tfm}/{name}.{suffix}"
                    if path not in files:
                        raise SystemExit(f"Missing {path}")
            if name.endswith(".Core"):
                for rid, filename in (("osx-arm64", "libaccesskit.dylib"), ("osx-x64", "libaccesskit.dylib"),
                                      ("win-x64", "accesskit.dll"), ("win-arm64", "accesskit.dll"),
                                      ("linux-x64", "libaccesskit.so")):
                    present = f"runtimes/{rid}/native/{filename}" in files
                    print("present" if present else "MISSING", "AccessKit", rid, flush=True)
                    if not present and (rid != "linux-x64" or args.require_linux):
                        raise SystemExit("Incomplete AccessKit assets")


def prepare(name):
    dest = work / name
    subprocess.run(["dotnet", "new", "iodine-app", "-n", name, "-o", dest, "--feed", feed,
                    "--tests", "false", "--no-update-check", *hive], check=True, cwd=work)
    app = dest / "src" / name
    project = app / f"{name}.csproj"
    tree = ET.parse(project)
    group = tree.find("ItemGroup")
    version = group.find("PackageReference").get("Version")
    for package in ("Iodine.Headless.CSUI", "Iodine.CSUI.Testing"):
        ET.SubElement(group, "PackageReference", Include=package, Version=version)
    framework = tree.find("PropertyGroup/TargetFramework")
    framework.tag, framework.text = "TargetFrameworks", "net10.0;net11.0"
    ET.indent(tree, space="  ")
    tree.write(project, encoding="unicode")
    (app / "Counter.cs").unlink()
    if name == "Dispatch":
        files = ["Dispatch", "DispatchChecks", "Picker"]
    else:
        files = ["Samples"]
        for sample in ("Bridge", "Charter"):
            folder = app / sample
            folder.mkdir()
            for source in (root / "samples" / f"Iodine.CSUI.{sample}").glob("*.cs"):
                if source.name != "Program.cs":
                    shutil.copyfile(source, folder / source.name)
        if name == "Scoped":
            files.append("Picker")
            subprocess.run(["patch", "-p1", "-F", "0", "-i", here / "scoped.patch"], cwd=app, check=True)
    for file in files:
        target = "Program" if file in ("Samples", "Dispatch") else file
        shutil.copyfile(here / f"{file}.cs", app / f"{target}.cs")


parser = argparse.ArgumentParser()
parser.add_argument("feed", type=Path)
parser.add_argument("destination", type=Path)
parser.add_argument("--require-linux", action="store_true")
args = parser.parse_args()
feed, work = args.feed.resolve(), args.destination.resolve()
if work.is_relative_to(root):
    raise SystemExit("Choose a new directory outside the checkout")
check_feed(feed)
work.mkdir(parents=True)
template, = feed.glob("Iodine.CSUI.Templates.*.nupkg")
hive = ["--debug:custom-hive", str(work / "hive")]
subprocess.run(["dotnet", "new", "install", template, *hive], check=True, cwd=work)
for name in ("Reference", "Scoped", "Dispatch"):
    prepare(name)


def lines(path):
    return sum(1 for line in path.read_text().splitlines() if line.strip() and not line.lstrip().startswith("//"))


total = 0
for source in ("Bridge/BridgeApp.cs", "Charter/CharterApp.cs", "Charter/Recipes.cs"):
    before, after = (lines(work / name / "src" / name / source) for name in ("Reference", "Scoped"))
    total += after - before
    print(f"{source}: {before} -> {after} ({after - before:+d})")
kit = lines(here / "Picker.cs")
print(f"Applications: {total:+d}, shared recipe: +{kit}, total: {total + kit:+d}")
