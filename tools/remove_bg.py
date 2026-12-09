"""立绘去底（仓库工具：python tools/remove_bg.py 源图 输出.png；需 numpy、scipy、pillow）（与 Editor 的 CharacterSpriteProcessor 同一套规则）：
1. 源图已有透明通道（≥20% 像素全透明）→ 保留原 alpha，只把 alpha<64 的噪点清零；
2. 否则：采样四角背景色，从四边做边缘连通泛洪；再把被包围、且与背景色几乎相同（色差<12）、
   面积≥0.08% 的封闭区域也视为背景（例如腋下）；边缘 3px 按色差羽化并去背景色溢色；
3. 去掉与主体不相连、面积<0.15% 的小碎块（溅射噪点、零散烟雾颗粒）。"""
import sys
import numpy as np
from PIL import Image
from scipy import ndimage as ndi

def process(src, dst, tol=34.0, soft=26.0, feather=3, hole_tol=12.0, hole_min=0.0008, island_min=0.0015):
    im = Image.open(src).convert('RGBA')
    a = np.asarray(im).astype(np.float32)
    h, w = a.shape[:2]
    rgb = a[..., :3]
    src_alpha = a[..., 3]
    if (src_alpha == 0).mean() >= 0.20:
        alpha = np.where(src_alpha < 64, 0.0, src_alpha)
        out_rgb = rgb
        mode = 'alpha'
    else:
        k = max(2, min(h, w) // 100)
        corners = np.concatenate([rgb[:k, :k].reshape(-1, 3), rgb[:k, -k:].reshape(-1, 3),
                                  rgb[-k:, :k].reshape(-1, 3), rgb[-k:, -k:].reshape(-1, 3)])
        bg = np.median(corners, axis=0)
        dist = np.sqrt(((rgb - bg) ** 2).sum(-1))
        near = dist < tol
        lab, n = ndi.label(near)
        border = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))) - {0}
        bgmask = np.isin(lab, list(border))
        # 封闭的大块纯背景色区域（手臂与躯干之间等）
        strict = dist < hole_tol
        slab, sn = ndi.label(strict & ~bgmask)
        if sn:
            sizes = ndi.sum(np.ones_like(dist), slab, index=np.arange(1, sn + 1))
            big = np.where(sizes >= hole_min * h * w)[0] + 1
            holes = np.isin(slab, big)
            # 用宽松阈值把孔洞扩展到其连通的近背景色区域，避免留下白圈
            hlab = np.isin(lab, np.unique(lab[holes]))
            bgmask |= hlab & near
        alpha = np.where(bgmask, 0.0, 255.0)
        grown = ndi.binary_dilation(bgmask, iterations=feather)
        edge = grown & ~bgmask
        t = np.clip((dist - tol) / soft, 0.0, 1.0)
        alpha = np.where(edge, np.minimum(alpha, t * 255.0), alpha)
        af = (alpha / 255.0)[..., None]
        fixed = np.clip((rgb - bg * (1.0 - af)) / np.maximum(af, 1e-3), 0, 255)
        out_rgb = np.where(edge[..., None], fixed, rgb)
        mode = 'flood bg=%s' % bg.round(0).tolist()
    # 去小碎块
    solid = alpha > 0
    lab, n = ndi.label(solid)
    if n > 1:
        sizes = ndi.sum(np.ones_like(alpha), lab, index=np.arange(1, n + 1))
        keep = np.zeros(n + 1, bool)
        keep[1:] = sizes >= island_min * h * w
        keep[np.argmax(sizes) + 1] = True
        alpha = np.where(keep[lab], alpha, 0.0)
    out = np.dstack([out_rgb, alpha]).astype(np.uint8)
    Image.fromarray(out, 'RGBA').save(dst, optimize=True)
    return f'{mode} transparent={(alpha == 0).mean() * 100:.1f}%'

if __name__ == '__main__':
    print(process(sys.argv[1], sys.argv[2]))
