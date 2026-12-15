"""Original high-level teaching icons in a common 64-pixel canvas."""

OUTLINE = "#283D48"
GOLD = "#E1AD52"
LEAF = "#65A77B"
TEAL = "#439FAA"
ROSE = "#DA8299"
BLUE = "#6B9DC8"
CREAM = "#F5E7BD"
GRAY = "#A4B6BE"


def path(d, fill="none", stroke=OUTLINE, width=2):
    return f'<path d="{d}" fill="{fill}" stroke="{stroke}" stroke-width="{width}"/>'


def ellipse(x, y, rx, ry, fill, stroke=OUTLINE, width=2):
    return f'<ellipse cx="{x}" cy="{y}" rx="{rx}" ry="{ry}" fill="{fill}" stroke="{stroke}" stroke-width="{width}"/>'


def box(x, y, w, h, fill, r=3):
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="{fill}" stroke="{OUTLINE}" stroke-width="2"/>'


def line(d, color=OUTLINE, width=2):
    return path(d, stroke=color, width=width)


def svg(*parts):
    return ('<svg xmlns="http://www.w3.org/2000/svg" width="64" height="64" viewBox="0 0 64 64">'
            '<g stroke-linecap="round" stroke-linejoin="round">' + "".join(parts) + '</g></svg>')


def sack(fill, label):
    return svg(path("M23 10h18l-4 9c3 5 13 12 15 23 2 11-5 15-20 15S10 53 12 42c2-11 12-18 15-23z", fill),
               line("M25 19h14"), box(19, 33, 26, 13, "#FAF4DF"),
               f'<text x="32" y="43" font-family="sans-serif" font-size="8" text-anchor="middle" fill="{OUTLINE}">{label}</text>')


def dots(pts, fill, radius=2.4):
    return "".join(ellipse(x, y, radius, radius, fill, width=1) for x, y in pts)


def grain(fill, kernel):
    return svg(line("M27 54 39 11"), *(ellipse(x, y, 4, 6, fill) for x, y in kernel),
               line("M28 49 17 38M33 35 49 28"))


def heap(fill, detail):
    return svg(path("M8 47c6-6 8-12 13-16l9-13c3-4 8-3 10 0l8 14 8 15z", fill),
               line("M9 47q23 8 47 0"), detail)


def tile(caption, colors):
    marks = [ellipse(17 + x*10, 22 + y*10, 3, 3, c) for y, row in enumerate(colors) for x, c in enumerate(row)]
    return svg(box(7, 11, 50, 43, "#E9F3F1"), *marks, line("M16 46h32", GRAY, 1.4), caption)


def feed_icons():
    return [
        ("原料", "高粱穗", "grain-sorghum", grain("#B45549", [(31,22),(39,19),(35,28),(42,24),(32,34),(38,32)])),
        ("原料", "豆粕碎片", "soy-meal", heap(CREAM, dots([(22,37),(30,30),(37,37),(43,43),(33,43)], GOLD))),
        ("原料", "菜籽粕", "rapeseed-meal", heap("#B28051", dots([(24,36),(32,27),(39,38),(23,44),(45,44)], "#714E34"))),
        ("原料", "米糠", "rice-bran", heap("#E6C78A", line("M21 42l3-2m5-8 3-2m3 10 3-2m4 7 4-2", "#997146"))),
        ("原料", "鱼粉", "fish-meal", sack("#C9DCE0", "FM")),
        ("原料", "麸皮", "wheat-bran", sack("#DDB779", "WB")),
        ("原料", "骨粉", "bone-meal", sack("#ECE6D9", "BM")),
        ("原料", "干草捆", "hay-bale", svg(box(9, 23, 46, 27, GOLD, 7),
            line("M23 23v27m17-27v27M12 29h9m6 4h10m7-5h7M12 42h8m7 2h10m7-6h7", "#86612B"))),
        ("原料", "青贮袋", "silage-bag", svg(box(13, 23, 39, 27, "#91C1A5", 11),
            line("M19 25v23m7-24v25m10-25v25m9-24v23", "#456953"), line("M26 22l9-11 8 10"))),
        ("原料", "饲用油脂", "feed-oil", svg(box(22, 9, 20, 8, GRAY),
            path("M24 17h16v9l8 8v19H16V34l8-8z", "#EDBF61"),
            path("M32 33c1 5 6 8 6 12a6 6 0 1 1-12 0c0-4 5-7 6-12z", "#FEF1C7"))),
        ("原料", "糖蜜", "molasses", svg(box(15, 13, 34, 8, GRAY), box(14, 21, 36, 33, "#905232", 8),
            box(20, 29, 24, 18, CREAM), path("M32 32c2 4 5 6 5 9a5 5 0 0 1-10 0c0-3 3-5 5-9z", "#B97E43"))),
        ("饲料形态", "圆柱颗粒料", "feed-pellets", svg(
            path("m12 35 15-14q4-3 7 0t0 7L20 42z", GOLD), ellipse(15,39,5,4,CREAM),
            path("m32 45 13-15q5-4 8 0t0 7L39 51z", GOLD), ellipse(36,48,5,4,CREAM),
            path("M20 49l9-7q4-1 6 3l-7 9z", "#D6AA65"), ellipse(24,53,4,3,CREAM))),
        ("饲料形态", "粉状饲料", "feed-mash", heap("#D3AA73",
             dots([(17,43),(25,36),(34,28),(41,35),(30,42),(39,44),(48,43)], "#9C6C38",1.5))),
        ("饲料形态", "碎粒料", "feed-crumbles", svg(*(path(d, "#D59B54") for d in
            ["m14 36 7-6 8 5-5 7-10-2z", "m30 26 6-9 10 6-3 10-11 1z",
             "m41 44 10-8 8 7-4 9-11 2z", "m17 50 10-6 8 6-8 8-10-4z"]))),
        ("饲料形态", "青饲草", "forage-cut", svg(
            line("M16 52q15-13 23-40", "#356A50",3), path("M28 40q-17-4-16-14 11-4 19 9z", LEAF),
            path("M32 31q8-13 21-12 0 11-19 16z", LEAF), path("M34 23q-9-6-7-16 10 0 12 11z", "#9AC593"))),
        ("饲料形态", "全混合日粮示意", "tmr-mix", svg(path("M9 33h46l-7 17H16z", "#D5E8DE"),
            line("M16 33l9-7 9 6 11-13 6 13", "#6C8353",3), dots([(20,24),(30,23),(42,28)], GOLD),
            line("M16 51h32"))),
        ("品质与营养", "水分检测示意", "feed-moisture", svg(
            path("M28 7c5 9 14 19 14 27a14 14 0 0 1-28 0c0-8 9-18 14-27z", BLUE),
            box(33,38,23,17,"#EDF4F5"),line("M38 49h13m-10-3v3m4-6v6m4-9v9"))),
        ("品质与营养", "粗纤维示意", "feed-fiber", svg(
            *(line(f"M{9+i*6} 49q12-21 18-38", "#558461",3) for i in range(5)),
            line("M20 36h23m-27 7h23", "#A6B976",2))),
        ("品质与营养", "蛋白质含量", "feed-protein", svg(
            line("M10 37 19 22 27 33 37 15 44 26 52 24 56 40 45 49", "#7768A7",3),
            dots([(10,37),(19,22),(27,33),(37,15),(44,26),(52,24),(56,40),(45,49)], "#BEB0DC",3))),
        ("品质与营养", "油脂含量示意", "feed-fat", svg(
            path("M29 8c5 10 17 21 17 31a17 17 0 0 1-34 0c0-10 12-21 17-31z", GOLD),
            line("M19 41q1 7 8 8", "#FFF1CE",3), dots([(51,15),(49,24),(55,31)], "#DB9F49"))),
        ("品质与营养", "矿物质标签", "feed-minerals", svg(
            path("m12 31 10-16h19l11 16-10 18H22z","#D3D9E8"),
            line("M12 31h40m-30-16 4 16-4 18m19-34-3 16 4 18", "#798BA9"))),
        ("品质与营养", "淀粉颗粒示意", "feed-starch", tile("",[[CREAM,GOLD,CREAM,CREAM],[CREAM,CREAM,GOLD,CREAM]])),
        ("品质与营养", "维生素标签", "feed-vitamin", sack("#D9D1ED", "VIT")),
        ("设备与采样", "饲料筒仓", "feed-silo", svg(
            path("M15 53V21l16-13 17 13v32z", "#BDC9CD"),
            line("M15 21h33m-30 9h27m-27 7h27m-27 7h27M23 54v5m17-5v5"),
            box(27,38,9,15,"#748F98",1))),
        ("设备与采样", "饲槽", "feed-trough", svg(path("M7 21h50l-7 22H14z","#BDD3D7"),
            line("M11 24q21 11 42 0", "#418477",3),line("M17 43v10m30-10v10"))),
        ("设备与采样", "饲料搅拌机", "feed-mixer", svg(box(15,15,33,31,"#CBDADD",9),
            line("M8 54h48m-37-8v8m24-8v8M19 30h25"), ellipse(31,30,7,8,TEAL),box(25,7,12,8,GRAY))),
        ("设备与采样", "饲料样品袋", "feed-sampling", svg(
            path("M18 8h27l6 48H13z", "#D2E8E4"),line("M18 15h28"), box(21,25,23,15,"#F7F8EE"),
            line("M25 30h14m-14 5h11"),dots([(21,46),(27,48),(36,47),(42,45)], GOLD,1.9))),
        ("设备与采样", "粒度筛分", "feed-sieve", svg(ellipse(32,24,22,10,GRAY),
            path("M10 25v12c0 6 14 11 22 11s22-5 22-11V25", "#D7E3E9"),
            ellipse(32,23,20,8,"#EFF4F6"),line("M15 22h34m-31 4h28m-24-9 4 13m6-14v14m9-13-3 13", "#768F98",1.4))),
        ("设备与采样", "原料称重", "feed-scale", svg(box(11,34,42,20,"#CADCE2",5),
            box(21,40,22,9,"#FAFCF6",1), line("M17 33h30M23 33l2-8m14 8-2-8"),
            path("M13 18h38l-3 6H16z", "#A8C0C8"), dots([(24,15),(30,14),(35,14),(40,15)],GOLD,1.7))),
        ("设备与采样", "量勺取样", "feed-scoop", svg(
            path("M10 38l22-15 8 9-20 16Q8 49 10 38z", "#C6D8E0"),
            path("m32 23 14-13 8 7L40 32z","#6D96A9"), dots([(16,39),(21,37),(20,42),(25,35)],GOLD,1.8))),
    ]


def records():
    for sub, name, key, img in feed_icons():
        yield ("饲料科学/" + sub, name, key, img)
    yield from cell_icons()
    yield from information_icons()
    yield from animal_science_icons()
    yield from basic_structures()


def cell_icons():
    border = ellipse(32, 32, 24, 22, "#DDEFE8")
    chrom = lambda x,y: line(f"M{x-3} {y-4}l6 8m0-8-6 8", "#86609B", 2)
    fiber = "#73A59E"
    return [
        ("细胞学/细胞周期", "间期细胞", "interphase", svg(border, ellipse(32,32,12,11,"#D8C9E6"),
            ellipse(34,31,4,4,"#A589B7"),line("M25 31q8-6 13 6","#86609B",1.5))),
        ("细胞学/细胞周期", "有丝分裂前期", "mitosis-prophase", svg(border,ellipse(32,31,13,12,"#E9DFEF"),
            *(chrom(x,y) for x,y in [(28,25),(37,29),(31,36)]))),
        ("细胞学/细胞周期", "有丝分裂中期", "mitosis-metaphase", svg(border,
            *(line(f"M14 32Q18 {y-2} 32 {y}M50 32Q46 {y-2} 32 {y}",fiber,1.2) for y in (22,31,40)),
            *(chrom(32,y) for y in (22,31,40)), dots([(14,32),(50,32)],TEAL))),
        ("细胞学/细胞周期", "有丝分裂后期", "mitosis-anaphase", svg(border,
            *(line(f"M13 32L25 {y}l3-4m23 4L39 {y}l-3-4",fiber,1.4) for y in (23,32,41)),
            *(line(f"M{a} {y-3}l{b} 3l{-b} 3","#86609B",2) for y in (23,32,41) for a,b in [(27,-3),(37,3)]),
            dots([(13,32),(51,32)],TEAL))),
        ("细胞学/细胞周期", "有丝分裂末期", "mitosis-telophase", svg(
            path("M7 32c0-17 12-23 23-13h4c11-10 23-4 23 13s-12 23-23 13h-4C19 55 7 49 7 32z","#DDEFE8"),
            ellipse(21,32,7,8,"#D8C9E6"),ellipse(43,32,7,8,"#D8C9E6"))),
        ("组织学/显微备片", "H&E 染色切片示意", "he-section", svg(box(7,13,50,38,"#E7EFF6",4),
            path("M16 26q11-11 23-2l10 8q-12 12-24 7z","#E695B0","#BF6590"),
            dots([(23,28),(29,34),(35,27),(39,33),(44,31)], "#7966A3",1.8))),
        ("组织学/显微备片", "石蜡包埋块示意", "paraffin-block", svg(
            path("m10 24 14-10h30L41 24z","#FFF0C9"),path("M10 24h31v25H10z","#E8C892"),
            path("m41 24 13-10v24L41 49z","#E0B879"), path("m16 29 10-2 8 10-12 6z","#CE829C"))),
    ]


def information_icons():
    axes=line("M12 10v42h43")
    return [
        ("生信/统计与可视化","PCA 主成分散点示意","pca-points",svg(axes,
            dots([(20,34),(23,28),(25,36),(27,31),(30,29)],BLUE,1.6),
            dots([(36,23),(38,19),(42,26),(44,17),(48,22)],ROSE,1.6))),
        ("生信/统计与可视化","ROC 曲线示意","roc",svg(axes,line("M12 52 54 12",GRAY,1.2),
            path("M12 52Q14 21 54 12",stroke="#177F79",width=3))),
        ("生信/统计与可视化","精确率召回率曲线","precision-recall",svg(axes,
            path("M13 14h11v3h8v5h7v7h7v9h8v11",stroke="#4779AB",width=2.7))),
        ("生信/统计与可视化","样本相关性矩阵","sample-correlation",svg(
            *(box(10+c*11,10+r*11,10,10,[BLUE,GRAY,ROSE,CREAM][(abs(c-r))%4],1) for r in range(4) for c in range(4)))),
        ("生信/统计与可视化","多组数据交集","set-overlap",svg(
            ellipse(25,28,15,15,"#B8D9E7"),ellipse(39,28,15,15,"#F3CAAA"),
            path("M32 15q16 14 0 27-16-13 0-27z","#C4BECC"))),
        ("生信/基因组示意","基因组浏览轨迹","genome-tracks",svg(
            line("M8 17h48m-48 13h48M8 45h48",GRAY),
            box(12,13,9,8,TEAL,1),box(26,13,14,8,TEAL,1),box(47,13,7,8,TEAL,1),
            box(18,26,16,8,BLUE,1),box(39,26,11,8,BLUE,1),
            path("M9 45h8v-4h7v-6h12v4h9v6z",ROSE))),
        ("生信/系统发育","系统发育树示意","phylogenetic-tree",svg(
            line("M9 32h12m0-15v31m0-31h13m-13 31h13m0-38v14m0-14h14m-14 14h14m-14 17v14m0-14h14m-14 14h14"),
            dots([(52,10),(52,24)],TEAL),dots([(52,41),(52,55)],GOLD))),
        ("生信/比较分析","基因组共线性示意","comparative-synteny",svg(
            box(8,11,48,9,"#E1ECF5"),box(8,44,48,9,"#F4E6D6"),
            path("M13 20h9L37 44h-8z","#94C3C4"),path("M34 20h10L26 44h-8z","#DDBFB6"))),
        ("生信/数据文件和流程","数据质控概览","quality-check",svg(box(10,9,39,45,"#E5EEF9",3),
            line("M17 21h24m-24 9h16m-16 8h13",BLUE,2),ellipse(47,45,10,10,"#DBEEE5"),
            line("m43 45 3 3 5-5","#3E906D",2))),
    ]


def animal_science_icons():
    return [
        ("动物科学/解剖生理","反刍动物复胃示意","ruminant-stomach",svg(
            path("M18 14q-12 2-10 19 0 13 14 19 15 5 19-7 4-7-3-18-6-18-20-13z","#D6ABAA"),
            ellipse(42,21,8,7,"#F1CB9C"),ellipse(50,33,8,9,"#AEC6BE"),
            path("M29 45q7-9 16-8l11 5q-6 12-22 13z","#D8A4BC"),
            line("M22 8q0 9 6 13",OUTLINE,3))),
        ("动物科学/解剖生理","禽卵结构示意","egg-anatomy",svg(
            path("M11 36q0-13 13-20c8-4 19-4 24 4 7 8 8 21-1 28C35 59 11 51 11 36z","#F2E4BF"),
            ellipse(32,34,14,11,"#FFF9E5"),ellipse(32,34,8,8,GOLD))),
        ("动物科学/营养与管理","动物生长曲线示意","animal-growth",svg(
            line("M10 10v44h45"),path("M12 49q12 3 21-17t21-14",stroke="#387C69",width=3),
            dots([(17,49),(30,38),(41,23),(54,18)],GOLD,2))),
        ("动物科学/营养与管理","个体耳标", "ear-tag",svg(
            path("M24 9h17l8 15v28H16V24z","#F0CD6F"),
            ellipse(32,17,4,4,"#F7F8F5"),line("M23 32h17m-17 8h17", "#60522D"))),
        ("动物科学/营养与管理","草地放牧示意","grazing-pasture",svg(
            path("M7 49q11-13 24 0 16-17 26-2v9H7z","#91BA8B"),
            line("M16 50V27m9 17 1-16m17 19V25m9 21 4-18","#437554"),
            ellipse(44,14,7,7,"#F4D481"))),
        ("动物科学/营养与管理","圈舍通风示意","barn-ventilation",svg(
            path("M10 28 32 11 54 28v25H10z","#D9E6E3"),box(25,38,14,15,"#77A69B",0),
            ellipse(32,26,6,5,"#DFF2EF"),line("M6 57h52m-14-9 9-4m-9-2 9-4","#2A887D",2))),
    ]


def basic_structures():
    membrane = "".join(ellipse(9+i*6.5, 24, 2.7, 2.7, BLUE, width=1)+
        ellipse(9+i*6.5, 40, 2.7, 2.7, BLUE, width=1)+
        line(f"M{8+i*6.5} 27v4m2 2v4", "#6889A0", 1.2) for i in range(8))
    grana=[]
    for x,y in [(21,27),(31,34),(42,23),(45,37)]:
        for offset in range(3):
            grana.append(line(f"M{x-3} {y+3*offset}h6", "#406D49", 1.7))
    return [
        ("细胞学/细胞与细胞器","叶绿体","chloroplast",svg(ellipse(32,32,23,16,"#BBDAA5"),
            ellipse(32,32,19,12,"#D2E9BF",LEAF,1.3),*grana,line("M22 30 30 36m5 2 7-10","#72A16C",1.4))),
        ("细胞学/细胞与细胞器","溶酶体示意","lysosome",svg(ellipse(32,32,18,17,"#F3DDE7"),
            dots([(22,29),(28,22),(37,22),(40,30),(35,37),(26,38),(30,30)],"#C16185",2.3))),
        ("细胞学/细胞与细胞器","过氧化物酶体示意","peroxisome",svg(ellipse(32,32,19,17,"#D5EAF1"),
            path("m23 29 15-5 5 12-15 5z","#80B4CA"),line("m26 30 4 9m2-11 4 9m1-11 4 9","#426E84",1.2))),
        ("细胞学/细胞与细胞器","植物细胞中央液泡","plant-vacuole",svg(box(9,12,46,40,"#DCEBC8",5),
            box(16,18,34,26,"#BFE1E9",8),ellipse(48,44,4,4,"#C6AAD9",width=1.3))),
        ("细胞学/细胞膜","磷脂双分子层示意","cell-bilayer",svg(membrane,
            path("M28 19q5-3 9 0v25q-4 3-9 0z","#B399C4"),line("M32 21v22","#704F88",1.6))),
        ("组织学/结缔与肌组织","脂肪组织示意","adipose-tissue",svg(
            *(ellipse(x,y,r,r,"#F5E9C6","#C19B5A",1.5) for x,y,r in [(20,22,10),(39,23,10),(25,39,10),(44,42,10),(12,40,4)]),
            dots([(13,24),(45,25),(22,46),(49,40)],"#8F699B",2))),
        ("组织学/结缔与肌组织","透明软骨示意","hyaline-cartilage",svg(box(8,10,48,44,"#E7DBEF",9),
            *(ellipse(x,y,6,4,"#D1B8DE","#A489B6",1.2) for x,y in [(19,21),(36,24),(23,42),(43,39)]),
            dots([(19,21),(36,24),(23,42),(43,39)],"#805B96",2))),
        ("组织学/结缔与肌组织","密质骨骨单位示意","compact-bone-osteon",svg(ellipse(32,32,21,21,"#F0DDC6"),
            *(ellipse(32,32,r,r,"none","#BA916A",1.6) for r in (17,13,9)),ellipse(32,32,4,4,ROSE),
            dots([(27,19),(45,29),(36,46),(18,35),(26,39)],"#8E6C54",1.7))),
        ("组织学/结缔与肌组织","弹性纤维示意","elastic-fibers",svg(box(8,11,48,42,"#F4EAF4",7),
            *(line(f"M12 {y}q8-8 15 0t14 0t11 1", "#A878A4",2) for y in (19,26,33,40,47)))),
        ("组织学/神经组织","神经组织示意","nerve-tissue",svg(
            line("M29 33 16 19l-7 2m9 0-3-9m12 23-14 7-2 6m24-15 16 8 5-3m-6 3 3 7m-22-15 5-18 6-4",BLUE,2.4),
            ellipse(30,32,8,8,"#ACCBDA"),ellipse(31,32,3,3,"#8A70A0"),
            dots([(11,31),(48,19),(25,50),(45,53)],"#AD94BC",2.3))),
        ("医学/影像与临床器材","CT 检查设备","ct-scanner",svg(box(17,8,37,41,"#DCE7ED",10),
            ellipse(36,28,11,11,"#F6F9FC"),box(8,30,33,6,BLUE,2),line("M16 36v16m13-16v16m-17 0h22"))),
        ("医学/影像与临床器材","胸部 X 光片示意","xray-chest",svg(box(11,8,42,48,"#29465A"),
            line("M32 17v29", "#BDD5E1"),*(line(f"M15 {y}q9 5 16 0m2 0q8 5 16 0","#BDD5E1",1.6) for y in (22,27,32,37,42)))),
        ("医学/影像与临床器材","病床监护","hospital-bed-monitor",svg(box(39,9,17,16,"#DEEEE9",3),
            line("M42 18h4l2-5 2 6h3M47 25v13", "#447D78",1.6),
            line("M9 47v-25m47 25V31M8 46h48m-43 0v8m38-8v8"),box(11,30,42,11,"#BEDAE9"),
            box(13,26,12,7,"#E3EEF4"))),
        ("医学/影像与临床器材","牙科诊疗椅","dental-chair",svg(
            path("m9 18 6-5 15 17h19v9H24z","#B9D5DC"),line("M28 40v12m-8 0h27M45 8h11v16M40 23h16"),
            box(37,22,17,7,"#E6EDF4"))),
        ("医学/影像与临床器材","听力测听设备","audiometry",svg(
            box(9,10,46,43,"#E0EDF2",4),box(16,16,31,22,"#F8FCFD"),
            line("M20 22h22m-22 5h22m-22 5h22",GRAY,1),
            line("m20 29 8-7 7 4 7-5", "#4C8DA3",1.9),dots([(22,45),(42,45)],TEAL,2.6))),
    ]
