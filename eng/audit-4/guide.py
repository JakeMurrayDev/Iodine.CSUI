"""Can a package consumer compile the scoped examples with the guide's reference?"""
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
example = re.search(r'<PackageReference Include="Iodine\.Headless\.CSUI"[^>]+/>', guide)
if not example:
    raise SystemExit("Show the Headless PackageReference in the guide")
reference = ET.fromstring(example.group())
if reference.get("Version") != headless.get("Version"):
    raise SystemExit("The guide and template must use the same version")
packages.append(reference)

with TemporaryDirectory() as tmp:
    folder = Path(tmp)
    shutil.copyfile(source.parents[1] / "NuGet.config", folder / "NuGet.config")
    shutil.copyfile(site / "snippets/ScopedComponents.cs", folder / "ScopedComponents.cs")
    project.write(folder / "Guide.csproj")
    subprocess.run(["dotnet", "build", "-c", "Release", "-warnaserror"], cwd=folder, check=True)
    print("Scoped guide examples build against the feed")
