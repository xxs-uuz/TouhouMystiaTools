"""Build an offline, pinned data bundle. No npm install or remote code execution."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import urllib.request
import zipfile

HOME = Path(__file__).resolve().parent
BUNDLE = HOME / "izakaya-data.zip"
REV = "477b3ae747306773ca279d2a7ea98239aa1ca6f0"
REPO = "AnYiEE/touhou-mystia-izakaya-assistant"
FILES = {
    "foods": ("foods", "31f7e18f43a4d170025151c94f7e0763a35fbdc3"),
    "ingredients": ("ingredients", "a7c47f3c95584a9781f4347674ed388aaa9833cf"),
    "drinks": ("beverages", "4a3d272b31b832c19c016cade36ec54e44bb1a40"),
    "guests": ("guests/special", "abde9eb0b6aad93a76d177c773d68e730da6d758"),
    "normal": ("guests/normal", "a79f0132f1d6a8e6b09741fecfa09dcf1ba77e54"),
    "tags": ("tags/tagFacts.ts", "d6a301de848ba7b9ab3138a90b2f63dcf00f9d20"),
    "LICENSE": ("LICENSE", "162676cbef614cc119c0469097f6868178019f95"),
}


def load():
    with zipfile.ZipFile(BUNDLE) as z:
        manifest = json.loads(z.read("manifest.json"))
        data = z.read("catalog.json")
        if manifest["revision"] != REV or hashlib.sha256(data).hexdigest() != manifest["catalog_sha256"]:
            raise ValueError("Incorrect or damaged catalog")
        return json.loads(data)


def refresh(offline=False):
    from concurrent.futures import ThreadPoolExecutor
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        def fetch(k):
            part, digest = FILES[k]
            src = part if k == "LICENSE" else "app/domain/data/" + (part if k == "tags" else part + "/records.ts")
            if offline:
                with zipfile.ZipFile(BUNDLE) as z:
                    blob=z.read(src)
            else:
                with urllib.request.urlopen(f"https://raw.githubusercontent.com/{REPO}/{REV}/{src}", timeout=30) as r:
                    blob = r.read()
            if hashlib.sha1(f"blob {len(blob)}\0".encode()+blob).hexdigest() != digest:
                raise ValueError(f"Source hash mismatch: {src}")
            dst = root / (k if k == "LICENSE" else k+".ts")
            dst.write_bytes(blob)
            return src, dst
        with ThreadPoolExecutor(3) as pool:
            files = list(pool.map(fetch, FILES))
        env = dict(os.environ)
        if not env.get("NODE_PATH"):
            env["NODE_PATH"] = subprocess.check_output(["npm.cmd" if os.name=="nt" else "npm","root","-g"],text=True).strip()
        data = subprocess.check_output(["node",HOME/"extract.cjs",root], env=env)
        catalog = json.loads(data)
        manifest = dict(repository=REPO,revision=REV,website="https://izakaya.cc/",
                        catalog_sha256=hashlib.sha256(data).hexdigest(),license="AGPL-3.0")
        fd, name = tempfile.mkstemp(dir=HOME,suffix=".part")
        os.close(fd)
        try:
            with zipfile.ZipFile(name,"w",zipfile.ZIP_DEFLATED) as z:
                for src,dst in files:
                    z.write(dst,src)
                z.writestr("catalog.json",data)
                z.writestr("manifest.json",json.dumps(manifest))
            os.replace(name,BUNDLE)
        finally:
            Path(name).unlink(missing_ok=True)
        print({k:len(v) for k,v in catalog.items()})


if __name__ == "__main__":
    import sys
    refresh("--offline" in sys.argv)
