"""给小队立绘烘一层“逆光轮廓光”（NIKKE 式边缘光）。

做法：沿不透明区域内侧边缘取一条渐隐光带，按边缘朝向加权（光从左上后方打来），
用滤色（screen）叠到原色上。只动 RGB，不动透明度。

用法：python tools/SpriteRim/bake_rim.py 输出预览目录 文件1.png [文件2.png ...] [--write]
不带 --write 只出预览（深色底），带 --write 才覆盖原文件。原文件请先备份到 _to_delete/。
"""
import sys, os
import numpy as np
import cv2

RIM_COLOR = np.array([1.0, 0.94, 0.84], np.float32)   # 暖白
STRENGTH = 0.55          # 光带最亮处的叠加强度
WIDTH_RATIO = 0.0065     # 光带宽度（占图高）
LIGHT = np.array([-0.45, -1.0], np.float32)  # 光源方向（图像坐标：x 向右，y 向下）→ 左上
AMBIENT = 0.22           # 背光侧边缘也留一点点


def bake(path):
    img = cv2.imread(path, cv2.IMREAD_UNCHANGED)
    assert img is not None and img.shape[2] == 4, path
    h = img.shape[0]
    a = img[..., 3]
    solid = (a >= 128).astype(np.uint8)
    r = max(4.0, h * WIDTH_RATIO)
    d = cv2.distanceTransform(solid, cv2.DIST_L2, 5)
    band = np.clip(1.0 - d / r, 0, 1) ** 1.6 * solid
    # 边缘外法线：模糊后的 alpha 梯度的反方向
    k = int(r * 2) | 1
    sm = cv2.GaussianBlur(a.astype(np.float32) / 255.0, (k, k), 0)
    gx = cv2.Sobel(sm, cv2.CV_32F, 1, 0, ksize=3)
    gy = cv2.Sobel(sm, cv2.CV_32F, 0, 1, ksize=3)
    n = np.sqrt(gx * gx + gy * gy) + 1e-6
    L = LIGHT / np.linalg.norm(LIGHT)
    facing = np.clip((-gx / n) * L[0] + (-gy / n) * L[1], 0, 1)
    w = band * (AMBIENT + (1 - AMBIENT) * facing) * STRENGTH
    rgb = img[..., :3][..., ::-1].astype(np.float32) / 255.0
    rim = w[..., None] * RIM_COLOR[None, None, :]
    out = 1 - (1 - rgb) * (1 - rim)
    res = img.copy()
    res[..., :3] = (np.clip(out, 0, 1)[..., ::-1] * 255 + 0.5).astype(np.uint8)
    return res


def preview(res):
    a = res[..., 3:4].astype(np.float32) / 255.0
    bg = np.array([46, 40, 40], np.float32)
    return (res[..., :3] * a + bg * (1 - a)).astype(np.uint8)


if __name__ == "__main__":
    args = [x for x in sys.argv[1:] if x != "--write"]
    write = "--write" in sys.argv
    outdir, files = args[0], args[1:]
    os.makedirs(outdir, exist_ok=True)
    for f in files:
        res = bake(f)
        cv2.imwrite(os.path.join(outdir, os.path.basename(f)[:-4] + "_rim.jpg"), preview(res))
        if write:
            cv2.imwrite(f, res)
        print(("写入 " if write else "预览 ") + f)
