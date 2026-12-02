"""Original OPW-22 comparison fixtures drawn on small integer pixel grids."""

from PIL import Image, ImageDraw


def terrain(name, size):
    image = Image.new("RGBA", size)
    colors = {
        "mosaic": ((75, 92, 96), (106, 127, 119), (35, 44, 49)),
        "gravel": ((114, 94, 70), (137, 117, 83), (91, 77, 58)),
        "canal": ((36, 76, 100), (48, 113, 130), (22, 52, 69)),
    }
    low, high, seam = colors[name]
    draw = ImageDraw.Draw(image)
    width, height = size
    for y in range(height):
        for x in range(width):
            grain = ((x * 173 + y * 229 + x * y * 31) ^ (x * 17 + y * 23)) % 23 - 11
            if name == "mosaic":
                offset_x = x + (y // 8 % 2) * 5
                color = seam if offset_x % 10 == 0 or y % 8 == 0 else (
                    high if (offset_x // 10 + y // 8) % 2 else low
                )
            elif name == "canal":
                wave = (y + abs(x % 24 - 12) // 3) % 11
                color = high if wave < 2 else seam if wave == 8 else low
            else:
                color = high if grain > 8 else seam if grain < -8 else low
            draw.point((x, y), tuple(channel + grain for channel in color) + (255,))
    if name == "canal":
        draw.line((0, 40, width - 1, 40), fill="#a58462", width=2)
        draw.line((0, 42, width - 1, 42), fill="#34404b", width=2)
        for x in range(3, width, 9):
            draw.line((x, 43, x + 1, 46), fill="#c6a37c")
    return image


def sprite(name, size):
    image = Image.new("RGBA", size, (210, 41, 177, 0))
    draw = ImageDraw.Draw(image)
    if name == "scout":
        draw.polygon(
            [(4, 17), (8, 11), (8, 5), (11, 3), (16, 5), (17, 7),
             (25, 4), (25, 7), (19, 10), (18, 19), (22, 23), (16, 23),
             (12, 19), (9, 23), (4, 23), (8, 17)],
            fill="#335b58", outline="#192c33",
        )
        draw.line([(10, 7), (13, 5), (15, 7)], fill="#e1d3a3")
        draw.line([(9, 12), (13, 11), (17, 13)], fill="#83d3af")
        draw.line([(16, 9), (24, 5)], fill="#ffca70")
        draw.point((14, 8), fill="#e9f4ce")
    elif name == "pennant":
        draw.line((7, 3, 7, 26), fill="#dfc198", width=2)
        draw.polygon(
            [(9, 4), (16, 4), (19, 6), (27, 8), (23, 12), (25, 16), (16, 15), (9, 13)],
            fill="#a0345d", outline="#512842",
        )
        draw.line([(10, 5), (16, 5), (19, 7), (25, 8)], fill="#f46d8a")
        draw.line((12, 8, 17, 12), fill="#ffcc72")
        draw.line((16, 8, 12, 12), fill="#ffcc72")
        draw.line((6, 25, 10, 27), fill="#482c49")
    elif name == "moth":
        draw.polygon(
            [(2, 6), (12, 4), (20, 10), (27, 5), (37, 7), (33, 17),
             (26, 23), (21, 21), (17, 24), (8, 20)],
            fill=(108, 169, 236, 80),
        )
        draw.polygon([(6, 8), (12, 7), (20, 13), (15, 20), (10, 17)],
                     fill=(147, 217, 240, 178))
        draw.polygon([(20, 13), (28, 8), (32, 9), (29, 17), (25, 20)],
                     fill=(175, 233, 255, 164))
        draw.line([(16, 8), (20, 13), (22, 23)], fill="#412f59", width=2)
        draw.line([(7, 10), (15, 13), (16, 16)], fill="#d9f9ff")
        draw.line([(22, 13), (29, 12)], fill="#d9f9ff")
    else:
        width, height = size
        for y in range(height):
            for x in range(width):
                dx, dy = x - 15, y - 15
                radius_sq = dx * dx + dy * dy
                alpha = max(0, 190 - abs(radius_sq - 70) * 4)
                if alpha:
                    draw.point((x, y), (100 + alpha // 3, 182, 255, alpha))
        draw.line((12, 15, 18, 15), fill="#eefaff")
        draw.line((15, 12, 15, 18), fill="#eefaff")
        draw.point((4, 7), fill=(124, 213, 252, 144))
        draw.point((25, 22), fill=(124, 213, 252, 144))
    return image


def structure(name, size):
    image = Image.new("RGBA", size)
    draw = ImageDraw.Draw(image)
    if name == "beacon":
        draw.ellipse((9, 37, 38, 48), fill=(24, 30, 50, 80))
        draw.ellipse((13, 39, 34, 46), fill=(24, 30, 50, 138))
        draw.polygon([(17, 41), (19, 18), (30, 18), (32, 41)],
                     fill="#89645e", outline="#422f45")
        draw.line((22, 22, 21, 39), fill="#deb893", width=2)
        draw.polygon([(17, 18), (15, 11), (24, 5), (34, 11), (32, 18)],
                     fill="#b1706d", outline="#422f45")
        draw.rectangle((21, 10, 28, 16), fill="#ffd385", outline="#743b52")
        draw.line((16, 18, 32, 18), fill="#e2a681")
        draw.line((16, 40, 32, 40), fill="#f2bc8f")
    elif name == "storehouse":
        draw.polygon([(11, 45), (11, 25), (30, 19), (56, 27), (56, 44), (31, 54)],
                     fill="#a78466", outline="#4f3e4a")
        draw.polygon([(31, 29), (56, 24), (56, 44), (31, 54)], fill="#79545c")
        draw.polygon([(6, 26), (25, 8), (46, 11), (62, 25), (31, 36)],
                     fill="#84608c", outline="#4d3459")
        draw.polygon([(6, 26), (25, 8), (31, 36)], fill="#b486ad", outline="#4d3459")
        for offset in range(4, 26, 5):
            draw.line((29 + offset, 11 + offset // 4, 31 + offset, 34 - offset // 3),
                      fill="#b68eae")
        draw.polygon([(34, 50), (34, 40), (41, 38), (41, 47)], fill="#432f3e")
        draw.line((46, 38, 52, 36), fill="#efcb7d", width=2)
    else:
        draw.polygon([(8, 40), (31, 27), (65, 36), (43, 53)],
                     fill="#665b63", outline="#382e3b")
        draw.polygon([(19, 38), (20, 23), (26, 20), (28, 38), (24, 43)], fill="#ad9d83")
        draw.polygon([(43, 44), (44, 23), (53, 26), (53, 42), (47, 48)], fill="#9d8476")
        draw.polygon([(18, 27), (22, 18), (34, 10), (49, 16), (54, 29),
                      (45, 28), (40, 20), (33, 19), (27, 24), (26, 29)],
                     fill="#d1bea2", outline="#605464")
        draw.line([(25, 20), (34, 14), (44, 18)], fill="#f4dcc0")
        draw.line((28, 21, 30, 24), fill="#766567")
        draw.line((38, 14, 37, 19), fill="#766567")
        draw.line((45, 19, 42, 22), fill="#766567")
        draw.line((30, 37, 41, 40), fill="#a99179")
        draw.line((28, 40, 41, 43), fill="#a99179")
    return image
