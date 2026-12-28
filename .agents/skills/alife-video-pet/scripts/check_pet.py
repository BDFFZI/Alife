"""Inspect one WebM or load a folder/ZIP with Alife's own VideoDeskPetPack.cs."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess as sp
import tempfile

import numpy as np
from PIL import Image


def require(condition, message):
    if not condition:
        raise ValueError(message)


def load_pack(source, repo, work):
    loader = repo / "Sources/Alife.Function/Alife.Function.DeskPet.Video/VideoDeskPet/VideoDeskPetPack.cs"
    shutil.copyfile(loader, work / loader.name)
    shutil.copyfile(Path(__file__).with_name("Load.cs"), work / "Load.cs")
    (work / "Loader.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>'
        '<Nullable>enable</Nullable><OutputType>Exe</OutputType></PropertyGroup></Project>')
    (work / "NuGet.Config").write_text('<configuration><packageSources><clear/></packageSources></configuration>')
    result = sp.run(["dotnet", "build", "Loader.csproj", "--nologo", "-v:q", "-m:1"],
                    cwd=work, stdout=sp.PIPE)
    require(result.returncode == 0, result.stdout.decode("utf-8", errors="replace"))
    return json.loads(sp.check_output(["dotnet", "bin/Debug/net10.0/Loader.dll", source, work / "pack"],
                                      cwd=work))


def scan(file, eyes):
    require(file.stat().st_size <= 24 * 1024**2, f"{file.name} 超过 24 MiB")
    probe = json.loads(sp.check_output(["ffprobe", "-v", "error", "-f", "matroska", "-show_format",
                                        "-show_streams", "-of", "json", file]))
    video = next(s for s in probe["streams"] if s["codec_type"] == "video")
    w, h = video["width"], video["height"]
    duration = float(probe["format"]["duration"])
    require(video["codec_name"] == "vp9" and 16 <= min(w, h) and max(w, h) <= 1024
            and 0 < duration <= 15, f"{file.name} 视频规格不合格")
    if eyes:
        x, y, width, height = eyes
        require(x >= 0 and y >= 0 and 0 < width <= w-x and 0 < height <= h-y, "眼区超出画布")
        low = np.full((h, w), 255, np.uint8)
        high = np.zeros_like(low)
        visible = np.zeros_like(low, dtype=bool)
    frames, edges, bottoms, hashes = 0, 0, [], set()
    size = w*h*4
    cmd = ["ffmpeg", "-nostdin", "-v", "error", "-xerror", "-threads", "2", "-f", "matroska",
           "-c:v", "libvpx-vp9", "-i", file, "-map", "0:v:0", "-an", "-fps_mode", "passthrough",
           "-pix_fmt", "rgba", "-threads", "1", "-f", "rawvideo", "-"]
    with sp.Popen(cmd, stdout=sp.PIPE) as proc:
        try:
            while raw := proc.stdout.read(size):
                require(len(raw) == size, "解码帧不完整")
                rgba = np.frombuffer(raw, np.uint8).reshape(h, w, 4)
                alpha = rgba[:, :, 3]
                if frames == 0:
                    first = raw
                    scaled = np.asarray(Image.fromarray(alpha).resize((40, 40), Image.Resampling.BILINEAR))
                    require(np.sum(scaled < 8) >= 4 and np.sum(scaled > 200) >= 4,
                            f"{file.name} 首帧缺少透明背景或可见主体")
                rows = np.flatnonzero(alpha.max(axis=1) > 127)
                require(rows.size, f"{file.name} 第 {frames+1} 帧主体不可见")
                bottoms.append(int(rows[-1])+1)
                edges = max(edges, int(alpha[[0, -1], :].max()), int(alpha[:, [0, -1]].max()))
                if eyes:
                    lum = np.asarray(Image.fromarray(rgba).convert("L"), dtype=np.float32)
                    gray = (133 + (lum-133)*(alpha/255.)).round().astype(np.uint8)
                    visible |= alpha > 127
                    np.minimum(low, gray, out=low)
                    np.maximum(high, gray, out=high)
                frames += 1
                hashes.add(hashlib.sha256(raw).digest())
                last = raw
        finally:
            proc.stdout.close()
        require(proc.wait() == 0 and frames, f"{file.name} 解码失败")
    result = dict(size=[w, h], seconds=duration, fps=video["avg_frame_rate"], frames=frames,
                  distinctRGBA=len(hashes), bottomRange=[min(bottoms), max(bottoms)],
                  edgeAlphaMax=edges, sameEnds=first == last,
                  audio=[s["codec_name"] for s in probe["streams"] if s["codec_type"] == "audio"],
                  sha256=hashlib.sha256(file.read_bytes()).hexdigest())
    if eyes:
        visible[y:y+height, x:x+width] = False
        require(visible.any(), "眼区遮住了全部主体")
        result["changeOutsideEyesPct"] = round(float(((high-low)[visible] > 14).mean()) * 100, 2)
    return result


def audit(args, work):
    source = args.input.absolute()
    if source.is_file() and source.suffix.lower() == ".webm":
        return {source.name: scan(source, args.eyes)}
    require(source.is_dir() or (source.is_file() and source.suffix.lower() == ".zip"),
            "请提供独立 WebM、角色包目录或单个角色 ZIP")
    pack = load_pack(source, args.repo, work)
    folder = Path(pack["folder"])
    canvas = [pack["Size"]["Width"], pack["Size"]["Height"]]
    warnings = []
    if pack["Name"] and pack["Name"] != folder.name:
        warnings.append("清单 Name 与目录名不同，交付时核对")
    mouth = pack["Mouth"]
    if mouth:
        with Image.open(folder / mouth["File"]) as im:
            im.load()
            require(im.width % 4 == 0 and mouth["X"]+im.width//4 <= canvas[0]
                    and mouth["Y"]+im.height <= canvas[1], "嘴型图无法四等分或超出画布")
    clips, stats = pack["clips"], {}
    for key, file in clips.items():
        if args.idle_only and key != "idle":
            continue
        if file not in stats:
            stats[file] = scan(folder / file, args.eyes if file == clips["idle"] else None)
        if not key.startswith("/"):
            require(stats[file]["size"] == canvas, f"{file} 与角色画布不符")
    if not args.idle_only:
        for name, show in pack["Performances"].items():
            layers = list(show["Slots"].values())
            takes = [stats[slot["File"]] for slot in layers]
            seconds = [take["seconds"] for take in takes]
            require(all(t["size"] == takes[0]["size"] for t in takes)
                    and max(seconds) - min(seconds) <= .050001, f"{name} 站位视频尺寸或时长不一致")
            w, h = takes[0]["size"]
            require(all(s["X"] <= w and s["Y"] <= h for s in layers), f"{name} 站位超界")
    if stats[clips["idle"]]["distinctRGBA"] == 1:
        warnings.append("待机整段静止")
    return dict(name=folder.name, canvas=canvas, loaded=True, registered=len(set(clips.values())),
                decoded=len(stats), warnings=warnings, bindings=clips, videos=stats)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path)
    parser.add_argument("--repo", type=Path, default=Path(__file__).resolve().parents[4],
                        help="trusted Alife source checkout used for pack inspection")
    parser.add_argument("--eyes", nargs=4, type=int, metavar=("X", "Y", "W", "H"),
                        help="measure visible motion outside this eye rectangle in idle or single clip")
    parser.add_argument("--idle-only", action="store_true", help="load pack, decode only idle")
    options = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="alife-pet-") as scratch:
        print(json.dumps(audit(options, Path(scratch)), indent=2, ensure_ascii=False))
