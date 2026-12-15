"""Draw the rig motion preview curves (curves.csv from RigMotionPreview) as one PNG.

usage: python plot_rig_motion.py <curves.csv> <chart.png>
"""
import csv
import sys

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402

TEXT = "#191919"
TEXT_2 = "#666666"
GRID = "#e6e6e6"
SERIES = ["#257de0", "#f47230", "#00b894", "#f2a600"]
TURN_BAND = "#cce3fd"
WINDOW_BAND = "#efefef"
SPEECH_BAND = "#f5f5f5"


def read(path):
    with open(path, newline="", encoding="utf-8") as f:
        rows = list(csv.DictReader(f))
    cols = {k: [] for k in rows[0]}
    for r in rows:
        for k, v in r.items():
            try:
                cols[k].append(float(v))
            except ValueError:
                cols[k].append(v)
    return cols


def spans(t, flags):
    out, start = [], None
    for ti, on in zip(t, flags):
        if on and start is None:
            start = ti
        if not on and start is not None:
            out.append((start, ti))
            start = None
    if start is not None:
        out.append((start, t[-1]))
    return out


def style(ax, title, unit):
    ax.set_title(title, loc="left", fontsize=10, color=TEXT, pad=4)
    ax.set_ylabel(unit, fontsize=8, color=TEXT_2)
    ax.grid(axis="y", color=GRID, linewidth=0.8)
    ax.tick_params(colors=TEXT_2, labelsize=8, length=0)
    for side in ("top", "right", "left"):
        ax.spines[side].set_visible(False)
    ax.spines["bottom"].set_color("#cccccc")


def legend(ax):
    ax.legend(loc="upper left", bbox_to_anchor=(1.01, 1.0), fontsize=8, frameon=False)


def line(ax, t, y, i, label):
    ax.plot(t, y, color=SERIES[i], linewidth=2, label=label, solid_capstyle="round")


def main():
    c = read(sys.argv[1])
    out = sys.argv[2]
    t = c["time"]
    turn = spans(t, [m == 2 for m in c["drag_mode"]])
    window = spans(t, [m == 1 for m in c["drag_mode"]])
    speech = spans(t, [v == 1 for v in c["talking"]])

    fig, axes = plt.subplots(5, 1, figsize=(15, 13), sharex=True,
                             gridspec_kw={"height_ratios": [1.4, 1, 0.8, 1, 0.9]})
    fig.patch.set_facecolor("white")

    for ax in axes:
        for a, b in turn:
            ax.axvspan(a, b, color=TURN_BAND, linewidth=0, zorder=0)
        for a, b in window:
            ax.axvspan(a, b, color=WINDOW_BAND, linewidth=0, zorder=0)

    # 1. Head and body.
    ax = axes[0]
    target_x = [-v for v in c["target_yaw"]]
    ax.plot(t, target_x, color=TEXT_2, linewidth=1, linestyle=(0, (4, 3)), label="Head target X\n(cursor or drag)")
    line(ax, t, c["ParamAngleX"], 0, "ParamAngleX")
    line(ax, t, c["ParamAngleY"], 1, "ParamAngleY")
    line(ax, t, c["ParamAngleZ"], 2, "ParamAngleZ")
    line(ax, t, c["ParamBodyAngleX"], 3, "ParamBodyAngleX")
    style(ax, "Head and body: springs toward the cursor, or a modifier-drag; body follows the head a little", "degrees")
    legend(ax)
    bottom = ax.get_ylim()[0]
    for a, b in turn:
        ax.text((a + b) / 2, bottom * 0.95, "modifier-drag turns her", ha="center", fontsize=8, color=TEXT_2)
    for a, b in window:
        ax.text((a + b) / 2, bottom * 0.95, "plain drag moves the window", ha="center", fontsize=8, color=TEXT_2)

    # 2. Eyeballs.
    ax = axes[1]
    line(ax, t, c["ParamEyeBallX"], 0, "ParamEyeBallX")
    line(ax, t, c["ParamEyeBallY"], 1, "ParamEyeBallY")
    ax.set_ylim(-1.05, 1.05)
    style(ax, "Eyeballs: lead the head, then settle a little ahead of it; tiny saccades on top", "-1 to 1")
    legend(ax)

    # 3. Eyelids and blink starts.
    ax = axes[2]
    line(ax, t, c["ParamEyeLOpen"], 0, "ParamEyeLOpen\n= ParamEyeROpen")
    n = 0
    for ti, s, d, g in zip(t, c["blink_start"], c["blink_double"], c["blink_gaze"]):
        if s != 1:
            continue
        n += 1
        kind = "double" if d == 1 else ("gaze shift" if g == 1 else "timer")
        ax.annotate(kind, (ti, 1.02), xytext=(0, 6 + 10 * (n % 2)), textcoords="offset points",
                    ha="center", fontsize=7, color=TEXT_2)
        ax.plot([ti], [1.02], marker="v", markersize=6, color=TEXT_2, linestyle="none")
    ax.set_ylim(-0.05, 1.4)
    style(ax, "Eyelids: one blink scheduler, random 2-6 s, double blinks, a blink on big gaze shifts", "open 0-1")
    legend(ax)

    # 4. Mouth.
    ax = axes[3]
    for a, b in speech:
        ax.axvspan(a, b, ymin=0, ymax=0.04, color=TEXT_2, linewidth=0, zorder=1)
    line(ax, t, c["ParamMouthOpenY"], 0, "ParamMouthOpenY")
    line(ax, t, c["ParamMouthForm"], 1, "ParamMouthForm")
    ax.set_ylim(-1.05, 1.05)
    style(ax, "Mouth: lip-sync visemes from the voice WAV, smoothed, shut in silence (dark strip: voice playing)", "-1 to 1")
    legend(ax)

    # 5. Breath and excitement (both 0-1).
    ax = axes[4]
    line(ax, t, c["ParamBreath"], 0, "ParamBreath")
    line(ax, t, c["excitement"], 1, "Excitement input")
    ax.set_ylim(-0.05, 1.1)
    style(ax, "Breath: a slow 0-1 cycle that speeds up with excitement", "0-1")
    legend(ax)
    ax.set_xlabel("seconds", fontsize=9, color=TEXT_2)

    fig.suptitle("Happi live 2D rig: shared motion system, CPU preview (JUH-318)", x=0.01, ha="left",
                 fontsize=13, color=TEXT)
    fig.tight_layout(rect=(0, 0, 1, 0.97))
    fig.savefig(out, dpi=110)
    print("wrote", out)


if __name__ == "__main__":
    main()
