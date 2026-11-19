"""Freeze the installed Windows backend into a Unity player's EEG folder."""
import argparse
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player_directory", type=Path)
    args = parser.parse_args()
    source = Path(__file__).resolve().parent
    folder = args.player_directory.resolve() / "EEG"
    with tempfile.TemporaryDirectory() as scratch:
        subprocess.run([sys.executable, "-m", "PyInstaller", "--noconfirm", "--onedir",
            "--console", "--name", "PaperCoffinEEG", "--distpath", str(folder),
            "--workpath", scratch, "--specpath", scratch, "--collect-all", "brainflow",
            "--collect-all", "websockets", "--copy-metadata", "brainflow",
            str(source / "player_entry.py")], check=True)
    config = folder / "player.json"
    if not config.exists():
        shutil.copyfile(source.parent / "config/example.json", config)


if __name__ == "__main__":
    main()
