"""Populate the Windows publish staging directory with the pinned Harmony runtime."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from urllib.request import urlopen
from zipfile import ZipFile

JRE = "OpenJDK17U-jre_x64_windows_hotspot_17.0.21.1_2.zip"
SDK = "hosScrcpy-1.0.18-beta.jar"
JRE_ROOT = "jdk-17.0.21.1+2-jre/"
CACHE = Path(__file__).resolve().parents[3] / "artifacts" / "harmony-runtime-cache"


def cached(name, url, digest):
    CACHE.mkdir(parents=True, exist_ok=True)
    target = CACHE / name
    if target.is_file() and sha256(target) == digest:
        return target
    with tempfile.NamedTemporaryFile(dir=CACHE, delete=False) as download:
        partial = Path(download.name)
    try:
        with urlopen(url, timeout=90) as response, partial.open("wb") as output:
            shutil.copyfileobj(response, output)
        if sha256(partial) != digest:
            raise ValueError(f"SHA-256 mismatch for {name}")
        os.replace(partial, target)
        return target
    finally:
        partial.unlink(missing_ok=True)


def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def publish(destination):
    jre = cached(JRE, f"https://github.com/adoptium/temurin17-binaries/releases/download/jdk-17.0.21.1%2B2/{JRE}",
                 "739d8f2fd286dc2736d55cc8c9260980baefd275ad48cda242335bb0f08e0795")
    sdk = cached(SDK, f"https://raw.githubusercontent.com/ns-zzj/dsh-hos-scrcpy/c2f94df15542d471f8c5d9908a78e335041caa4f/resources/{SDK}",
                 "2ce60b1893cc2be471a8cd7eab7e4127e41921f1f89a32a134c730ba15c8c0fd")
    with ZipFile(jre) as archive:
        for entry in archive.infolist():
            if entry.is_dir():
                continue
            if not entry.filename.startswith(JRE_ROOT):
                raise ValueError("Unexpected JRE archive layout")
            target = destination / "java" / entry.filename[len(JRE_ROOT):]
            target.parent.mkdir(parents=True, exist_ok=True)
            with archive.open(entry) as source, target.open("wb") as output:
                shutil.copyfileobj(source, output)
    shutil.copyfile(sdk, destination / SDK)
    shutil.copyfile(Path(__file__).with_name("RUNTIME-NOTICES.txt"), destination / "RUNTIME-NOTICES.txt")
    expected_hdc = {
        "hdc.exe": "80e34de548e0aaa87919a258ca7a5877ae740d4ad94abd6e744a3278db16a25c",
        "libusb_shared.dll": "e58e48e59b6b178e62cd8fa16e441b42d957d9a6721cb484cb34e54ceadf167e",
        "NOTICE.txt": "45664d1a732d46d69a576887ce2483bb8174f46959a9afd453ad3c28381cc6f4",
    }
    for name, digest in expected_hdc.items():
        if sha256(destination / "hdc" / name) != digest:
            raise ValueError(f"Packaged HDC file does not match public SDK: {name}")
    if os.name == "nt":
        java = destination / "java/bin/java.exe"
        def launcher_compatible(path):
            value = str(path)
            return value.encode("mbcs", errors="replace").decode("mbcs") == value and all(ord(c) <= 0xffff for c in value)

        roots = [tempfile.gettempdir(), os.environ.get("LOCALAPPDATA"), Path.cwd()]
        probe_root = next((path for path in roots if path and launcher_compatible(path) and os.access(path, os.W_OK)), None)
        if probe_root is None:
            raise ValueError("Set TEMP to a writable path supported by Java 17 before publishing.")
        with tempfile.TemporaryDirectory(dir=probe_root) as work:
            shutil.copyfile(destination / "vrpso-harmony.jar", Path(work) / "bridge.jar")
            shutil.copyfile(destination / SDK, Path(work) / "sdk.jar")
            # The Java 17 Windows launcher uses ANSI internally to locate java.dll.
            # Use a private copy for the probe when its install path cannot round-trip.
            if not launcher_compatible(java):
                shutil.copytree(destination / "java", Path(work) / "java")
                java = Path(work) / "java/bin/java.exe"
            probe = subprocess.run([java, "-Dfile.encoding=UTF-8", "-cp", "bridge.jar;sdk.jar", "HarmonyBridge", "--selftest"],
                                   cwd=work, env={**os.environ, "VRPSO_HDC_PATH": str(destination / "hdc/hdc.exe")},
                                   capture_output=True, timeout=20, check=True)
        if probe.stdout != bytes.fromhex("01000000"):
            raise ValueError("Bundled Java / HOScrcpy bridge handshake failed")
        subprocess.run([destination / "hdc/hdc.exe", "-v"], capture_output=True, timeout=10, check=True)


if __name__ == "__main__":
    publish(Path(sys.argv[1]).resolve())
