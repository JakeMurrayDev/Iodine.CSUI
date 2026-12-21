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
example = re.search(r'<(?:Package|Project)Reference Include="[^"]*Iodine.Headless.CSUI[^"]*"[^>]+/>', guide)
if not example:
    raise SystemExit("Check the guide's reference by hand. The example changed.")


def build(reference):
    packages.append(reference)
    project.write(folder / "Guide.csproj")
    packages.remove(reference)
    return subprocess.run(["dotnet", "build", "-c", "Release"], cwd=folder,
                          stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)


with TemporaryDirectory() as tmp:
    folder = Path(tmp)
    shutil.copyfile(source.parents[1] / "NuGet.config", folder / "NuGet.config")
    shutil.copyfile(site / "snippets/ScopedComponents.cs", folder / "ScopedComponents.cs")
    shown = build(ET.fromstring(example.group()))
    if not shown.returncode:
        print("Guide reference builds from the feed")
    elif "MSB9008" in shown.stdout and "CS0234" in shown.stdout:
        print("GAP guide needs a sibling checkout (MSB9008, CS0234)")
    else:
        raise SystemExit(shown.stdout)
    fixed = build(headless)
    if fixed.returncode:
        raise SystemExit(fixed.stdout)
    print("Package reference builds the same examples")
