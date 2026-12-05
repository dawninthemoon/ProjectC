"""Build the offline Motion Lab ZIP using assets from the V2.3 checkout."""
import argparse
from pathlib import Path
from shutil import copy2, copytree, ignore_patterns
from tempfile import TemporaryDirectory
from zipfile import ZipFile, ZIP_DEFLATED


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, help="Destination ZIP path")
    args = parser.parse_args()
    here = Path(__file__).resolve().parent
    unity = here.parents[1] / "ProjectC.Client/Assets"
    with TemporaryDirectory() as temporary:
        work = Path(temporary)
        bundle = work / "ProjectC_Motion_Lab_V2"
        bundle.mkdir()
        for name in ("index.html", "lab.css", "renderer.js", "motions.js", "lab.js",
                     "project-data.js", "ProjectC_Motion_Lab_V2.json", "README.md"):
            copy2(here / name, bundle)
        for source, destination in (("Art/BattleV2/sprites", "sprites"),
                                    ("Resources/YakouCardSprite", "cards"),
                                    ("Resources/Portraits", "leaders")):
            copytree(unity / source, bundle / "assets" / destination, ignore=ignore_patterns("*.meta"))
        fonts = bundle / "assets/fonts"
        fonts.mkdir()
        for name in ("Pretendard-Medium.ttf", "Pretendard-SemiBold.ttf", "LICENSE_Pretendard.txt"):
            copy2(unity / "Fonts" / name, fonts)
        with ZipFile(args.output, "w", ZIP_DEFLATED) as archive:
            for path in sorted(bundle.rglob("*")):
                if path.is_file():
                    archive.write(path, path.relative_to(work))


if __name__ == "__main__":
    main()
