"""Cuts the LBD trailer together: title cards + recorded shots + music -> MP4.

Usage: python assemble.py <work_folder> <out.mp4>
work_folder holds cards/*.png (make_cards.py) and s1..s6/f_00000.jpg frames
(recorded in Unity at 30 fps). Needs imageio-ffmpeg (pip install imageio-ffmpeg).
"""
import os
import subprocess
import sys

import imageio_ffmpeg

FFMPEG = imageio_ffmpeg.get_ffmpeg_exe()
FPS = 30
HERE = os.path.dirname(os.path.abspath(__file__))

# (kind, source, seconds)
TIMELINE = [
    ("card", "title.png", 3.0),
    ("shot", "s1", 5.0),
    ("card", "t_maze.png", 1.6),
    ("shot", "s2", 3.5),
    ("shot", "s3", 5.0),
    ("card", "t_outsmart.png", 1.6),
    ("shot", "s4", 5.5),
    ("shot", "s5", 4.5),
    ("card", "t_cpu.png", 1.6),
    ("shot", "s6", 4.5),
    ("card", "end.png", 3.5),
]


def run(args):
    subprocess.run([FFMPEG, "-y", "-loglevel", "error"] + args, check=True)


def encode_args():
    return ["-c:v", "libx264", "-preset", "medium", "-crf", "18", "-pix_fmt", "yuv420p", "-r", str(FPS)]


def main(work, out):
    seg_dir = os.path.join(work, "segments")
    os.makedirs(seg_dir, exist_ok=True)
    segments = []
    t = 0.0
    hits = []
    outro = 0.0
    for n, (kind, src, dur) in enumerate(TIMELINE):
        seg = os.path.join(seg_dir, f"seg{n:02d}.mp4")
        fade = 0.25 if kind == "card" else 0.15
        vf = f"fade=t=in:st=0:d={fade},fade=t=out:st={dur - fade:.3f}:d={fade}"
        if kind == "card":
            # slow push-in on the still
            zoom = f"scale=2304:1296,zoompan=z='1+0.04*on/{int(dur * FPS)}':x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)':d={int(dur * FPS)}:s=1920x1080:fps={FPS}"
            run(["-loop", "1", "-i", os.path.join(work, "cards", src), "-t", f"{dur}",
                 "-vf", zoom + "," + vf] + encode_args() + [seg])
            if src == "end.png":
                outro = t
            elif n > 0:
                hits.append(t)
        else:
            run(["-framerate", str(FPS), "-i", os.path.join(work, src, "f_%05d.jpg"), "-t", f"{dur}",
                 "-vf", "scale=1920:1080," + vf] + encode_args() + [seg])
            if n == 1:
                hits.insert(0, t)  # the beat kicks in with the first gameplay shot
        segments.append(seg)
        t += dur
    total = t

    concat_list = os.path.join(seg_dir, "list.txt")
    with open(concat_list, "w") as f:
        for s in segments:
            f.write(f"file '{s}'\n")
    video = os.path.join(seg_dir, "video.mp4")
    run(["-f", "concat", "-safe", "0", "-i", concat_list, "-c", "copy", video])

    music = os.path.join(work, "music.wav")
    subprocess.run([sys.executable, os.path.join(HERE, "make_music.py"), music, f"{total:.2f}",
                    ",".join(f"{h:.2f}" for h in hits), f"{outro:.2f}"], check=True)

    run(["-i", video, "-i", music, "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-shortest", out])
    print(f"trailer written: {out} ({total:.1f}s, cuts at {', '.join(f'{h:.1f}' for h in hits)}, outro {outro:.1f})")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
