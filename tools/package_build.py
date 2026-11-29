"""Packs a built game and its AI into ONE folder you can copy to another computer.

    python tools/package_build.py --build UnityRTS/Builds/Zvezda --out Zvezda-package [--with-env]

Result (out/):  Zvezda.exe + its _Data folder, and next to it   ai/   (gateway, tools, RAG index, a copy of the game data in ai/GameData)
                SETUP_AI.bat   (run ONCE on the new computer: needs Python 3.11+; creates ai/.venv and installs the packages)
The game finds ai/ next to Zvezda.exe by itself. .venv, data (logs, database), tests and caches are never copied; ai/.env (your API key)
is copied only with --with-env - without it the new computer answers with the offline mock until an ai/.env is put there.
"""
import argparse
import shutil
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SKIP_DIRS = {".venv", "data", "tests", "__pycache__", ".pytest_cache"}

SETUP = r"""@echo off
cd /d "%~dp0ai"
where python >nul 2>nul || (echo Python 3.11 or newer is not installed. Get it from python.org and tick "Add to PATH". & pause & exit /b 1)
if exist .venv rmdir /s /q .venv
python -m venv .venv || (echo Could not create the virtual environment. & pause & exit /b 1)
.venv\Scripts\python -m pip install --quiet -r requirements.txt || (echo Package install failed. & pause & exit /b 1)
if not exist .env echo NOTE: no ai\.env here, so the AI runs in offline mock mode. Copy ai\.env.example to ai\.env and add your key.
echo Done. Start Zvezda.exe.
pause
"""


def ignore(_dir: str, names: list[str]) -> set[str]:
    return {n for n in names if n in SKIP_DIRS or n.endswith(".pyc") or n == ".env"}


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--build", required=True, help="folder with Zvezda.exe (the Unity build output)")
    ap.add_argument("--out", required=True)
    ap.add_argument("--with-env", action="store_true", help="also copy ai/.env (contains your API key)")
    a = ap.parse_args()
    build, out = Path(a.build), Path(a.out)
    if not any(build.glob("*.exe")):
        print(f"no .exe in {build}"); return 1
    if out.exists():
        shutil.rmtree(out)
    shutil.copytree(build, out)
    shutil.copytree(ROOT / "ai", out / "ai", ignore=ignore)
    shutil.copytree(ROOT / "UnityRTS" / "Assets" / "Resources" / "GameData", out / "ai" / "GameData")
    if a.with_env:
        env = ROOT / "ai" / ".env"
        if env.exists():
            shutil.copy(env, out / "ai" / ".env")
            print("ai/.env copied: the package now contains your API key - do not share it")
    (out / "SETUP_AI.bat").write_text(SETUP.replace("\n", "\r\n"), encoding="utf-8")
    print(f"ready: {out}  (copy the folder; on the new computer run SETUP_AI.bat once, then Zvezda.exe)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
