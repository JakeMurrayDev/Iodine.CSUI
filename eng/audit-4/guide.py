"""Can a package consumer compile the scoped examples after the guide's command adds the package?"""
from pathlib import Path
import re
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
import xml.etree.ElementTree as ET

site = Path(__file__).resolve().parents[2] / "site"
guide = (site / "content/components.html").read_text()
source = Path(sys.argv[1]).resolve()  # Dispatch project folder printed by the runner
project = ET.parse(source / "Dispatch.csproj")
packages = project.find("ItemGroup")
headless = packages.find("PackageReference[@Include='Iodine.Headless.CSUI']")
packages.remove(headless)
packages.remove(packages.find("PackageReference[@Include='Iodine.CSUI.Testing']"))
project.find("PropertyGroup/OutputType").text = "Library"
project.find("PropertyGroup/PublishAot").text = "false"
command = re.search(r"^dotnet add \S+ (package Iodine\.Headless\.CSUI\b.*)$", guide, re.MULTILINE)
if not command:
    raise SystemExit("Show the command that adds Headless in the guide")

with TemporaryDirectory() as tmp:
    folder = Path(tmp)
    shutil.copyfile(source.parents[1] / "NuGet.config", folder / "NuGet.config")
    shutil.copyfile(site / "snippets/ScopedComponents.cs", folder / "ScopedComponents.cs")
    project.write(folder / "Guide.csproj")
    subprocess.run(["dotnet", "add", "Guide.csproj", *command.group(1).split()], cwd=folder, check=True)
    added = ET.parse(folder / "Guide.csproj").find("ItemGroup/PackageReference[@Include='Iodine.Headless.CSUI']")
    if added is None or added.get("Version") != headless.get("Version"):
        raise SystemExit("The guide's command must add the template's version")
    subprocess.run(["dotnet", "build", "-c", "Release", "-warnaserror"], cwd=folder, check=True)
    print("Scoped guide examples build against the feed")
