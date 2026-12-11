# 哥特圣徽风格 HUD 按钮美术（BURST 菱形印记 + 蹲伏 / 射击 盾牌）生成脚本。
# 依赖：pip install cairocffi。输出到 Assets/_Project/Resources/HudButtons/*.png（.meta 由同目录 write_metas 生成）。
# 设计：所有“金属框”都画成灰度（亮面→暗面渐变 + 高光线 + 铆钉），运行时由 HUD 按状态染色（铁灰 / 琥珀 / 金 / 紫）；
# 底板是深色黑曜石，能量填充 / 内衬是纯白形状（运行时染色，Image.Filled 从下往上灌）。
import math, os, sys
import cairocffi as cairo

OUT = sys.argv[1] if len(sys.argv) > 1 else "out"
os.makedirs(OUT, exist_ok=True)

def surface(w, h):
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, w, h)
    c = cairo.Context(s); c.set_antialias(cairo.ANTIALIAS_BEST)
    return s, c

def save(s, name): s.write_to_png(os.path.join(OUT, name + ".png"))

def poly(c, pts):
    c.move_to(*pts[0])
    for p in pts[1:]: c.line_to(*p)
    c.close_path()

def bevel_stroke(c, path_fn, width, w, h):
    """灰度金属描边：底层暗边 → 亮面渐变（左上亮、右下暗）→ 中线高光 → 内侧细暗线。"""
    c.set_line_join(cairo.LINE_JOIN_ROUND)
    path_fn(); c.set_source_rgba(0.08, 0.08, 0.08, 1); c.set_line_width(width + 6); c.stroke()
    g = cairo.LinearGradient(0, 0, w, h)
    g.add_color_stop_rgb(0.0, 1.00, 1.00, 1.00)
    g.add_color_stop_rgb(0.45, 0.78, 0.78, 0.78)
    g.add_color_stop_rgb(0.55, 0.58, 0.58, 0.58)
    g.add_color_stop_rgb(1.0, 0.40, 0.40, 0.40)
    path_fn(); c.set_source(g); c.set_line_width(width); c.stroke()
    path_fn(); c.set_source_rgba(1, 1, 1, 0.55); c.set_line_width(max(1.5, width * 0.12)); c.stroke()

def rivet(c, x, y, r):
    c.arc(x, y, r + 2, 0, 2 * math.pi); c.set_source_rgba(0.05, 0.05, 0.05, 1); c.fill()
    g = cairo.RadialGradient(x - r * 0.35, y - r * 0.35, r * 0.1, x, y, r)
    g.add_color_stop_rgb(0, 1, 1, 1); g.add_color_stop_rgb(0.6, 0.7, 0.7, 0.7); g.add_color_stop_rgb(1, 0.35, 0.35, 0.35)
    c.arc(x, y, r, 0, 2 * math.pi); c.set_source(g); c.fill()

def glow_stroke(c, path_fn, base_w, steps=14, spread=26):
    for i in range(steps, 0, -1):
        k = i / steps
        path_fn(); c.set_source_rgba(1, 1, 1, 0.06 * (1 - k) + 0.01)
        c.set_line_width(base_w + spread * k); c.stroke()
    path_fn(); c.set_source_rgba(1, 1, 1, 0.9); c.set_line_width(base_w * 0.5); c.stroke()

# ---------------- BURST：菱形“蚀日”印记 ----------------
S = 512; C = S / 2
R_OUT = 226          # 外框中线到中心的“半对角”
FRAME = 24
R_IN = R_OUT - FRAME / 2 - 6

def diamond(r, cx=C, cy=C): return [(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)]

# 底板：黑曜石深色，中心微紫
s, c = surface(S, S)
poly(c, diamond(R_OUT))
g = cairo.RadialGradient(C, C * 0.9, 10, C, C, R_OUT)
g.add_color_stop_rgb(0, 0.16, 0.10, 0.20); g.add_color_stop_rgb(1, 0.04, 0.03, 0.05)
c.set_source(g); c.fill()
# 细纹：内菱形暗线两道
for rr in (R_IN - 26, R_IN - 52):
    poly(c, diamond(rr)); c.set_source_rgba(1, 1, 1, 0.05); c.set_line_width(2); c.stroke()
save(s, "burst_body")

# 能量填充形状（纯白，运行时 Filled Vertical 从下往上灌）
s, c = surface(S, S)
poly(c, diamond(R_IN))
g = cairo.RadialGradient(C, C - 40, 20, C, C, R_IN)            # 中心亮、边缘暗：染色后有“能量在发光”的纵深感
g.add_color_stop_rgba(0, 1, 1, 1, 1); g.add_color_stop_rgba(0.75, 0.80, 0.80, 0.80, 1); g.add_color_stop_rgba(1, 0.45, 0.45, 0.45, 1)
c.set_source(g); c.fill()
save(s, "burst_fill")

# 玻璃高光（盖在填充之上，左上一道斜光 + 内缘细亮线）
s, c = surface(S, S)
poly(c, diamond(R_IN)); c.clip()
g = cairo.LinearGradient(C - R_IN, C - R_IN, C, C)
g.add_color_stop_rgba(0, 1, 1, 1, 0.30); g.add_color_stop_rgba(0.55, 1, 1, 1, 0.06); g.add_color_stop_rgba(1, 1, 1, 1, 0)
poly(c, [(C, C - R_IN), (C + R_IN * 0.35, C - R_IN * 0.65), (C - R_IN * 0.65, C + R_IN * 0.35), (C - R_IN, C)]); c.set_source(g); c.fill()
c.reset_clip()
save(s, "burst_gloss")

# 金属外框（灰度，运行时染色）+ 四角铆钉 + 上下尖顶饰 + 内圈细线
s, c = surface(S, S)
bevel_stroke(c, lambda: poly(c, diamond(R_OUT)), FRAME, S, S)
poly(c, diamond(R_IN - 10)); c.set_source_rgba(0.85, 0.85, 0.85, 0.9); c.set_line_width(3); c.stroke()
for (x, y) in diamond(R_OUT):
    rivet(c, x, y, 11)
# 上下尖顶饰：小矛尖
for sgn in (-1, 1):
    tip = C + sgn * (R_OUT + 4)
    poly(c, [(C, tip + sgn * 22), (C + 9, tip - sgn * 4), (C - 9, tip - sgn * 4)])
    gg = cairo.LinearGradient(C - 9, 0, C + 9, 0); gg.add_color_stop_rgb(0, 1, 1, 1); gg.add_color_stop_rgb(1, 0.45, 0.45, 0.45)
    c.set_source(gg); c.fill()
save(s, "burst_frame")

# 蚀日印记（灰度水印，放在填充之上、文字之下）
s, c = surface(S, S)
r = 70
for i in range(16):
    a = i * math.pi / 8
    r1, r2 = r + 12, r + (34 if i % 2 == 0 else 22)
    c.move_to(C + math.cos(a) * r1, C + math.sin(a) * r1); c.line_to(C + math.cos(a) * r2, C + math.sin(a) * r2)
    c.set_source_rgba(1, 1, 1, 0.85); c.set_line_width(4 if i % 2 == 0 else 2.5); c.stroke()
c.arc(C, C, r, 0, 2 * math.pi); c.set_source_rgba(1, 1, 1, 0.9); c.set_line_width(5); c.stroke()
c.push_group()
c.arc(C, C, r - 8, 0, 2 * math.pi); c.set_source_rgba(1, 1, 1, 1); c.fill()
c.set_operator(cairo.OPERATOR_CLEAR); c.arc(C + 22, C - 14, r - 10, 0, 2 * math.pi); c.fill()
c.pop_group_to_source(); c.paint()
save(s, "burst_sigil")

# 外发光（就绪 / 爆发中呼吸）
s, c = surface(S, S)
glow_stroke(c, lambda: poly(c, diamond(R_OUT - 8)), 14, steps=18, spread=48)
save(s, "burst_glow")

# ---------------- 蹲伏 / 射击：哥特盾牌 ----------------
W, H = 456, 512
M = 22    # 边距（给描边和铆钉留位置）
def shield(inset=0.0):
    x0, x1 = M + inset, W - M - inset
    top = M + 18 + inset; dip = 14
    mid_y = H * 0.50
    bottom = H - M - inset
    c_ = SH_CTX[0]
    c_.move_to(x0, top - 10)                              # 左上角尖
    c_.curve_to(W * 0.30, top + dip * 0.2, W * 0.42, top + dip, W / 2, top + dip * 0.6)   # 上沿内凹
    c_.curve_to(W * 0.58, top + dip, W * 0.70, top + dip * 0.2, x1, top - 10)
    c_.line_to(x1, mid_y)
    c_.curve_to(x1, mid_y + (bottom - mid_y) * 0.55, W / 2 + (x1 - W / 2) * 0.45, bottom - 30, W / 2, bottom)
    c_.curve_to(W / 2 - (W / 2 - x0) * 0.45, bottom - 30, x0, mid_y + (bottom - mid_y) * 0.55, x0, mid_y)
    c_.close_path()
SH_CTX = [None]

s, c = surface(W, H); SH_CTX[0] = c
shield(4)
g = cairo.LinearGradient(0, 0, 0, H); g.add_color_stop_rgb(0, 0.13, 0.15, 0.16); g.add_color_stop_rgb(1, 0.04, 0.05, 0.06)
c.set_source(g); c.fill()
shield(40); c.set_source_rgba(1, 1, 1, 0.05); c.set_line_width(2); c.stroke()
save(s, "cover_body")

s, c = surface(W, H); SH_CTX[0] = c
shield(22)
g = cairo.RadialGradient(W / 2, H * 0.35, 20, W / 2, H * 0.45, H * 0.55)
g.add_color_stop_rgba(0, 1, 1, 1, 1); g.add_color_stop_rgba(0.7, 0.78, 0.78, 0.78, 1); g.add_color_stop_rgba(1, 0.45, 0.45, 0.45, 1)
c.set_source(g); c.fill()
# 盾面十字压纹（很淡）
c.move_to(W / 2, M + 60); c.line_to(W / 2, H - M - 70); c.move_to(M + 60, H * 0.36); c.line_to(W - M - 60, H * 0.36)
c.set_source_rgba(0, 0, 0, 0.12); c.set_line_width(14); c.stroke()
save(s, "cover_inner")

s, c = surface(W, H); SH_CTX[0] = c
bevel_stroke(c, lambda: shield(6), 22, W, H)
shield(26); c.set_source_rgba(0.85, 0.85, 0.85, 0.85); c.set_line_width(3); c.stroke()
for (x, y) in [(M + 8, M + 12), (W - M - 8, M + 12), (W / 2, M + 34), (M + 6, H * 0.48), (W - M - 6, H * 0.48)]:
    rivet(c, x, y, 10)
# 底部尖饰
poly(c, [(W / 2, H - 2), (W / 2 + 10, H - M - 10), (W / 2 - 10, H - M - 10)])
c.set_source_rgba(0.85, 0.85, 0.85, 1); c.fill()
save(s, "cover_frame")

s, c = surface(W, H); SH_CTX[0] = c
glow_stroke(c, lambda: shield(12), 12, steps=18, spread=40)
save(s, "cover_glow")
print("ok", OUT)
