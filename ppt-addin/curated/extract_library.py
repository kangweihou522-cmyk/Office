"""Classify supplied decks and make the plugin's portable curated library.

Run from the import work directory with inventory.json and thumbs/Dnn in place.
See README.md for the inventory format and the extraction/review workflow.
"""
import argparse
from collections import Counter, defaultdict
from copy import deepcopy
from dataclasses import dataclass
from hashlib import sha256
from io import BytesIO
import json
import math
from pathlib import Path
import re
import unicodedata
from uuid import UUID, uuid5
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

import numpy as np
from PIL import Image
from lxml import etree as ET
from scipy.ndimage import gaussian_filter
from native_parts import GRAPHIC_URIS, NS, SourceDeck, build, local, tag

ASSET_NS = UUID("6ad89a1a-bc42-4f1e-a66f-02a7c042795b")
UNSORTED = "b7196a39-cfc6-46d1-be18-e7e53e5d9512"
ICON_SHEETS = {1, 2, 19, 21, 22, 23}
SKIP = {2: {1, 3}, 9: {1}, 11: {1, 2}, 17: {1}, 19: {1, 3}, 21: {3}, 22: {3}, 23: {3}, 24: {1}}
FORMS = {"sp", "pic", "grpSp", "cxnSp", "graphicFrame"}
DEFAULT_PARK = (12192000, 6858000)
ICON_PAGE_LABELS = {
    2: {2: ("生活媒体/餐饮住宿","食品餐饮线性图标"),
        4: ("行业场景/教育校园","太空天体线性图标"),
        5: ("生活媒体/图片音视频","绘画设计线性图标"),
        6: ("生活媒体/生活通用","多彩日常徽标"),
        7: ("导航操作/界面线性","通用界面线性图标"),
        8: ("商务办公/文件文档","文件与界面实心图标"),
        9: ("导航操作/状态提醒","黑色通用实心图标"),
        10: ("导航操作/界面线性","工作与生活线性图标"),
        11: ("导航操作/状态提醒","黑色网页操作图标"),
        12: ("导航操作/界面线性","蓝灰界面线性图标"),
        13: ("生活媒体/生活通用","多彩圆形生活徽标")},
    19: {2: ("生活媒体/天气自然","天气灰色图标"),
        4: ("科技产品/设备终端","数码设备灰色图标"),
        5: ("生活媒体/运动休闲","棋牌娱乐灰色图标"),
        6: ("科技产品/软件应用","办公设计软件图标"),
        7: ("品牌标识/互联网标志","互联网平台标志"),
        8: ("商务办公/流程协作","商务工作灰色图标"),
        9: ("行业场景/医疗健康","医疗健康灰色图标"),
        10: ("生活媒体/餐饮住宿","饮食饮料灰色图标"),
        11: ("导航操作/方向箭头","手势与指针图标"),
        12: ("商务办公/会议沟通","沟通交流灰色图标"),
        13: ("地图交通/出行运输","汽车交通灰色图标"),
        14: ("生活媒体/运动休闲","运动项目灰色图标"),
        15: ("行业场景/零售商业","购物促销灰色图标"),
        16: ("地图交通/出行运输","旅游消费灰色图标"),
        17: ("商务办公/文件文档","办公用品灰色图标")},
    21: {1: ("商务办公/流程协作","黑色商务界面图标"),
         2: ("导航操作/状态提醒","黑色界面操作图标"),
         4: ("科技产品/设备终端","黑色设备与通信图标"),
         5: ("商务办公/文件文档","黑色办公实心图标"),
         6: ("导航操作/方向箭头","黑色导航与编辑图标"),
         7: ("商务办公/流程协作","黑色商务通用图标"),
         8: ("生活媒体/生活通用","黑色生活和服务图标")},
    22: {1: ("商务办公/流程协作","彩色商务插图"),
         2: ("品牌标识/软件与互联网","彩色应用和平台标志"),
         4: ("生活媒体/天气自然","彩色天气与生活插图"),
         5: ("科技产品/软件应用","彩色办公与软件插图"),
         6: ("科技产品/设备终端","小型办公用品与设备"),
         7: ("生活媒体/生活通用","彩色日用品与小家电")},
    23: {1: ("商务办公/流程协作","常用陈列图标"),
         2: ("商务办公/流程协作","扁平商务通用图标"),
         4: ("导航操作/界面线性","细线通用图标"),
         5: ("导航操作/状态提醒","实心常用图标"),
         6: ("生活媒体/生活通用","圆底生活图标"),
         7: ("科技产品/设备终端","蓝色工具与设备徽标"),
         8: ("商务办公/文件文档","蓝色报表与人物徽标")},
}
PAGE_ARC = re.compile(r"^\s*(\d{1,3}|LOGO|©|www\.?|\.{1,3}|稿|PAGE \d+)\s*$", re.I)
ADS = re.compile(r"逍遥资料微信公众号|关注公众号|全部免费领取|国科大\s*PPT\s*分享交流群|100\s*页合集下载|矢量可编辑图标库")
MARK = re.compile(r"www\.[a-zA-Z0-9_.\-]+|(?:http[s]?://)?(?:youka\.yanj\.cn|[a-z]+\.themegallery\.com)|chinakui\s*首发", re.I)
BOILER = re.compile(r"GK\s*design\s*有|中国最大的原创\s*PPT\s*素材站|上海锐普广告有限公司|中国最强的\s*PPT\s*制作团队|中国第一家精品\s*PPT|Here\s*to\s*add\s*your|lorem\s+ipsum", re.I)
HEAD = re.compile(r"在此添加标题|添加标题|您的标题|您的内容|点击添加|单击此处|Click\s*here|Text\s*here|YOUR\s*TEXT|YOUR\s*TIT", re.I)

CATEGORIES = [
    ("数据可视化/占比对比", "环形与占比", r"占比|比例|pie chart|donut|doughnut|圆环|百分比|环状|percentage"),
    ("数据可视化/趋势看板", "趋势图", r"趋势|增长趋势|趋势分析|折线|line chart|trend|曲线图|area chart|面积图"),
    ("数据可视化/排名榜单", "排名与柱状对比", r"柱状|柱形|条形|直方|bar chart|column chart|histogram|排名|ranking|podium"),
    ("数据可视化/指标卡组", "指标组合", r"计量表|仪表|kpi|数据图表|数据分析|统计图|数据演示|chart infographic|数据可视化|gauge|dashboard"),
    ("流程与步骤/时间轴", "时间轴与里程碑", r"时间轴|时间线|里程碑|timeline|milestone|gantt|甘特|编年|历程"),
    ("流程与步骤/循环闭环", "循环闭环", r"循环|环绕|cycle diagram|circular process|cycle|circle arrows|顺时针"),
    ("流程与步骤/阶段路线图", "阶段与递进", r"递进|阶梯|层层|阶段|路线图|roadmap|stair|pyramid|金字塔|progression"),
    ("流程与步骤/工作流程", "流程步骤", r"流程|步骤|工作路径|workflow|steps|process|sequence|flow.?chart"),
    ("逻辑结构/组织架构", "组织架构", r"组织架构|组织结构|架构图|organizational|organization chart|org chart|hierarchy"),
    ("逻辑结构/树状层级", "树状与发散关系", r"思维导图|发散|辐射|分支|聚合|树状|tree diagram|mind map|network diagram|hub.and.spoke"),
    ("逻辑结构/矩阵象限", "矩阵与模型", r"矩阵|象限|矩形图|matrix|venn|framework|模型|mckinsey|ansoff"),
    ("商务分析/SWOT", "SWOT分析", r"swot"),
    ("商务分析/产品对比", "方案对比", r"对比|比较|利弊|comparison|pros and cons|versus"),
    ("商务分析/商业模式", "商务与策略模型", r"商业模式|商业计划|商业策略|strategy|business plan|市场营销|sales funnel|漏斗|marketing"),
    ("地图与区域/区域高亮", "地图和地理分布", r"世界地图|区域地图|地图|地理|locations|world map|geograph|location map"),
    ("人物与团队/团队介绍", "人物与团队信息", r"人物图表|人物集|团队介绍|人员配置|team|people infographic|personnel"),
    ("版面组件/功能清单", "并列要点和清单", r"并列|列表|目录|contents|agenda|list diagram|options|parallel|summary|pictogram"),
    ("版面组件/多图卡片", "多栏卡片", r"卡片|多栏|方案卡|columns|grid|cards"),
    ("教学与说明/原理示意", "场景示意", r"说明图|概念图|示意|infographic|illustration|concept"),
]


def normalize(value):
    return re.sub(r"\s+", " ", unicodedata.normalize("NFKC", value)).strip()


def texts(node):
    return normalize(" ".join(t.text or "" for t in node.iter(tag("a", "t"))))


def png(image):
    out = BytesIO()
    image.save(out, "PNG", optimize=True)
    return out.getvalue()


def thumbnail_png(image):
    image = image.copy()
    image.thumbnail((192, 128), Image.Resampling.LANCZOS)
    if image.mode == "RGBA":
        flat = Image.new("RGB", image.size, "#F6F8FC")
        flat.paste(image, mask=image.getchannel("A"))
        image = flat
    return png(image.convert("RGB").quantize(colors=72, dither=Image.Dither.NONE))


def union(boxes):
    b = list(boxes)
    return (min(x[0] for x in b), min(x[1] for x in b), max(x[2] for x in b), max(x[3] for x in b))


def size(box):
    return max(0, box[2]-box[0]), max(0, box[3]-box[1])


def intersect(a, b):
    return max(0, min(a[2],b[2])-max(a[0],b[0])) * max(0, min(a[3],b[3])-max(a[1],b[1]))


def xfrm(node):
    for loc in ("p:spPr/a:xfrm", "p:grpSpPr/a:xfrm", "p:xfrm"):
        x = node.find(loc, NS)
        if x is not None:
            return x
    return None


def xy(node, child_tag, ax, ay, default=(0, 0)):
    child = node.find(tag("a", child_tag))
    return (int(child.get(ax, "0")), int(child.get(ay, "0"))) if child is not None else default


def bounds(node, transform=(1,1,0,0)):
    sx,sy,tx,ty = transform
    x = xfrm(node)
    if x is None:
        return None
    l,t = xy(x,"off","x","y")
    w,h = xy(x,"ext","cx","cy")
    if w < 0 or h < 0:
        return None
    l,t,w,h = l*sx+tx,t*sy+ty,w*sx,h*sy
    angle = int(x.get("rot", "0")) * math.pi / 10800000
    if angle:
        ww = abs(w*math.cos(angle)) + abs(h*math.sin(angle))
        hh = abs(w*math.sin(angle)) + abs(h*math.cos(angle))
        l,t,w,h = l+(w-ww)/2,t+(h-hh)/2,ww,hh
    return (l,t,l+w,t+h)


def nested_transform(node, parent):
    f = xfrm(node)
    if f is None or any(int(f.get(a, "0")) for a in ("rot","flipV","flipH") if f.get(a, "0").isdigit()) \
       or any(f.get(a) == "true" for a in ("flipV","flipH")):
        return None
    off = xy(f,"off","x","y")
    ext = xy(f,"ext","cx","cy")
    ch_off = xy(f,"chOff","x","y")
    ch_ext = xy(f,"chExt","cx","cy")
    if min(ch_ext) <= 0:
        return None
    sx,sy,tx,ty = parent
    fx,fy = ext[0]/ch_ext[0],ext[1]/ch_ext[1]
    return (sx*fx,sy*fy,(off[0]-ch_off[0]*fx)*sx+tx,(off[1]-ch_off[1]*fy)*sy+ty)


@dataclass
class Unit:
    node: object
    box: tuple
    matrix: tuple
    number: int


def top_units(tree, width, height, icon_page=False):
    units = []

    def visit(node, trans=(1,1,0,0)):
        kind = local(node)
        if kind not in FORMS:
            return
        box = bounds(node, trans)
        if box is None:
            return
        w,h = size(box)
        if kind == "graphicFrame":
            data = node.find("a:graphic/a:graphicData", NS)
            if data is None or data.get("uri") not in GRAPHIC_URIS:
                return
        if icon_page and kind == "grpSp" and (w > width*.245 or h > height*.252):
            child_matrix = nested_transform(node, trans)
            if child_matrix:
                for child in node:
                    visit(child, child_matrix)
                return
        units.append(Unit(node, box, trans, len(units)))

    for child in tree:
        visit(child)
    return units


def materialize(unit, extra=(1,1,0,0)):
    result = deepcopy(unit.node)
    f = xfrm(result)
    if f is None:
        return result
    sx,sy,tx,ty = unit.matrix
    xs,ys,xt,yt = extra
    off = f.find(tag("a","off"))
    ext = f.find(tag("a","ext"))
    if off is not None and ext is not None:
        off.set("x", str(round((int(off.get("x"))*sx+tx)*xs+xt)))
        off.set("y", str(round((int(off.get("y"))*sy+ty)*ys+yt)))
        ext.set("cx", str(round(int(ext.get("cx"))*sx*xs)))
        ext.set("cy", str(round(int(ext.get("cy"))*sy*ys)))
    return result


def wrap_icon(units, box, transform):
    # Keep each icon's stroke widths and glyph size under one native group scaling.
    # The artifact remains editable after ungrouping in PowerPoint.
    x,y = box[:2]
    w,h = size(box)
    sx,sy,tx,ty = transform
    group = ET.Element(tag("p","grpSp"))
    info = ET.SubElement(group, tag("p","nvGrpSpPr"))
    ET.SubElement(info,tag("p","cNvPr"),id="990000",name="图标")
    ET.SubElement(info,tag("p","cNvGrpSpPr"))
    ET.SubElement(info,tag("p","nvPr"))
    props = ET.SubElement(group,tag("p","grpSpPr"))
    xf = ET.SubElement(props,tag("a","xfrm"))
    for key,values in {
        "off":{"x":x*sx+tx, "y":y*sy+ty},
        "ext":{"cx":w*sx, "cy":h*sy},
        "chOff":{"x":x, "y":y},
        "chExt":{"cx":w, "cy":h},
    }.items():
        ET.SubElement(xf,tag("a",key),**{k:str(round(v)) for k,v in values.items()})
    for unit in units:
        group.append(materialize(unit))
    return [group]


def edit_copy(node):
    # Replace only recognized example marketing copy inside diagram labels.
    for paragraph in node.iter(tag("a","p")):
        runs = list(paragraph.iter(tag("a","t")))
        joined = " ".join(t.text or "" for t in runs)
        if runs and BOILER.search(joined):
            runs[0].text = "填写说明"
            for val in runs[1:]:
                val.text = ""
        else:
            for val in runs:
                if val.text:
                    val.text = MARK.sub("",val.text)
    return node


def outline_tokens(node):
    names = {"prstGeom","custGeom","pathLst","path","moveTo","lnTo","cubicBezTo","quadBezTo","arcTo","close","pt","gd","avLst"}
    out = []
    for child in node.iter():
        k = local(child)
        if k in names:
            out.append((k, tuple(sorted((a,v) for a,v in child.attrib.items()
                                        if a in {"prst","w","h","x","y","wR","hR","stAng","swAng","name","fmla"}))))
    return out


def vector_signature(units, box, semantic):
    w,h = size(box)
    if min(w,h) <= 0:
        return ""
    out = []
    for unit in units:
        b = unit.box
        node = unit.node
        geometry = outline_tokens(node)
        if local(node) in {"pic","graphicFrame"} or any(local(child) == "pic" for child in node.iter()):
            return ""
        sub = tuple(round(x*420) for x in ((b[0]-box[0])/w,(b[1]-box[1])/h,(b[2]-box[0])/w,(b[3]-box[1])/h))
        out.append((local(node),sub,geometry,semantic if len(units)==1 else ""))
    if not any(line[2] for line in out):
        return ""
    encoded = repr((round(w/max(w,h),2),round(h/max(w,h),2),out,semantic)).encode()
    return sha256(encoded).hexdigest()


def public_body(unit, cx, cy):
    w,h = size(unit.box)
    x,y = unit.box[0],unit.box[1]
    if w == 0 and h == 0:
        return False
    if unit.box[2] <= 0 or unit.box[3] <= 0 or x >= cx or y >= cy:
        return False
    text = texts(unit.node)
    if text and local(unit.node) in {"sp","cxnSp"}:
        if MARK.fullmatch(text) or text.lower().startswith(("www.", "http")):
            return False
        if PAGE_ARC.fullmatch(text) and (x > cx*.91 or y < cy*.085 or y > cy*.899):
            return False
        if (y < cy*.145 or y > cy*.865) and (MARK.search(text) or "图表大放送" in text or text.strip() in {"PPT图表","清风素材","图表研究院","PPT 图表","LOGO","Charts","Set Of Editable Shapes"}):
            return False
        if HEAD.search(text) and y < cy*.16 and w > cx*.25 and h < cy*.19:
            return False
    # Buttons, source banners and framing rectangles laid over the title/footer.
    if h < cy*.12 and (y > cy*.91 or y+h < cy*.11):
        if w > cx*.45 or local(unit.node) == "pic" or not text:
            return False
    if local(unit.node) == "pic" and w > cx*.93 and h > cy*.92:
        return False
    if w > cx*.95 and h > cy*.91 and not text and local(unit.node) == "sp":
        return False
    return True


def grouped_icon_units(units, cx, cy, large=False):
    keep = []
    for unit in units:
        w,h = size(unit.box)
        if min(w,h) <= 0 or min(w/cx,h/cy) < .0014 or w>cx*(.60 if large else .31) or h>cy*(.82 if large else .39):
            continue
        if unit.box[2] < cx*.012 or unit.box[3] < cy*.015 or unit.box[0] > cx*.983 or unit.box[1] > cy*.982:
            continue
        text = texts(unit.node)
        if text and (MARK.search(text) or len(text)>8 or text=="550" or ("图标" in text and len(text)>2)):
            continue
        if local(unit.node) == "graphicFrame":
            continue
        keep.append(unit)
    if not keep:
        return []
    # Merge the detached pieces of a native icon only when they're close and their
    # union still fits a single icon-sized cell.
    widths = [min(size(u.box)) for u in keep]
    median = float(np.quantile(widths,.80))
    gap = max(cx*.0013,min(cx*.0036,median*.16))
    limit = max(cx*.063,min(cx*.229,median*3.45))
    order = sorted(range(len(keep)),key=lambda i:keep[i].box[0])
    parents = list(range(len(keep)))
    bb = [u.box for u in keep]

    def find(i):
        while parents[i] != i:
            parents[i] = parents[parents[i]]
            i = parents[i]
        return i

    for row,i in enumerate(order):
        a = keep[i].box
        wa,ha = size(a)
        for j in order[row+1:]:
            b = keep[j].box
            if b[0]>a[2]+gap:
                break
            wb,hb = size(b)
            if b[1]>a[3]+gap or b[3]<a[1]-gap:
                continue
            ix,iy = min(a[2],b[2])-max(a[0],b[0]), min(a[3],b[3])-max(a[1],b[1])
            smaller = min(wa*ha,wb*hb)
            overlap = ix>0 and iy>0 and ix*iy >= smaller*.12
            adjacent = (ix>0 and ix>min(wa,wb)*.28 and iy>-gap) or (iy>0 and iy>min(ha,hb)*.28 and ix>-gap)
            if not overlap and not adjacent:
                continue
            i0,j0 = find(i),find(j)
            if i0==j0: continue
            joined = union([bb[i0],bb[j0]])
            if max(size(joined)) > limit and not overlap:
                continue
            if max(size(joined)) > limit*1.28:
                continue
            parents[j0] = i0
            bb[i0] = joined
    groups = defaultdict(list)
    for i,u in enumerate(keep):
        groups[find(i)].append(u)
    found = []
    for group in groups.values():
        ink = union(x.box for x in group)
        w,h = size(ink)
        if min(w,h) < max(cx*.0045, median*.24) or w>cx*(.58 if large else .285) or h>cy*(.80 if large else .37) or max(w,h)/min(w,h)>7:
            continue
        found.append((group,ink))
    found.sort(key=lambda x:(round((x[1][1]+x[1][3])/2/(cy*.017)), (x[1][0]+x[1][2])/2))
    return found


def crop(page, box, cx, cy, margin=0):
    dx,dy = page.width/cx,page.height/cy
    return page.crop((max(0,math.floor(box[0]*dx-margin)),max(0,math.floor(box[1]*dy-margin)),
                      min(page.width,math.ceil(box[2]*dx+margin)),min(page.height,math.ceil(box[3]*dy+margin))))


def icon_preview(image):
    data = np.asarray(image.convert("RGB"),dtype=np.int16)
    h,w = data.shape[:2]
    if min(h,w)<3:
        return None,None
    corners = np.stack([data[0,0],data[0,w-1],data[h-1,0],data[h-1,w-1]])
    bg = np.median(corners,axis=0)
    # Remove neutral slide backgrounds without recoloring the design itself.
    dist = np.max(np.abs(data-bg),axis=2)
    mask = dist >= 28
    if mask.mean()<.025 or mask.mean()>.985:
        return None,None
    ys,xs = np.where(mask)
    if max(xs)-min(xs)<2 or max(ys)-min(ys)<2:
        return None,None
    rgb = image.convert("RGBA")
    alpha = np.uint8(np.clip((dist-10)*11,0,255))
    rgb.putalpha(Image.fromarray(alpha))
    r = (int(min(xs)),int(min(ys)),int(max(xs))+1,int(max(ys))+1)
    rgb = rgb.crop(r)
    ratio = 188 / max(rgb.size)
    rgb = rgb.resize((max(1, round(rgb.width*ratio)),max(1, round(rgb.height*ratio))), Image.Resampling.LANCZOS)
    padded = Image.new("RGBA",(208,208))
    padded.alpha_composite(rgb,((208-rgb.width)//2,(208-rgb.height)//2))
    sample = padded.resize((26,26),Image.Resampling.LANCZOS)
    shape = np.asarray(sample.getchannel("A")) > 100
    matte = Image.new("RGBA",sample.size,"#F6F8FC")
    matte.alpha_composite(sample)
    pixels = np.asarray(matte.convert("RGB"),dtype=np.int16)
    hgrad = np.pad(np.abs(np.diff(pixels,axis=1)).max(axis=2),((0,0),(0,1)))
    vgrad = np.pad(np.abs(np.diff(pixels,axis=0)).max(axis=2),((0,1),(0,0)))
    interior_edges = ((hgrad+vgrad) > 60) & shape
    return padded, np.stack((shape,interior_edges))


def image_signature(image):
    gray = np.asarray(image.convert("L").resize((54,40),Image.Resampling.LANCZOS),dtype=np.float32)
    # Remove uniform canvas/gradation while retaining diagram edges and placements.
    h = np.pad(np.abs(np.diff(gray,axis=1)),((0,0),(0,1)))
    v = np.pad(np.abs(np.diff(gray,axis=0)),((0,1),(0,0)))
    ink = (h+v)>19
    return ink


def pure_label(value):
    return not (PAGE_ARC.fullmatch(value) or BOILER.search(value) or MARK.search(value) or HEAD.search(value))


def chart_title(slide):
    for t in slide["text"][:12]:
        value = normalize(t)
        if 3<=len(value)<=66 and pure_label(value) and not re.fullmatch(r'\d[\d\s.%/–-]+|Option ?\d+|STEP ?\d+',value,re.I):
            if re.search(r"图|矩阵|目录|模型|计划|流程|方案|对比|关系|Chart|Diagram|Infographic|Matrix|Process|Model|Map|Plan|Timeline|Contents",value,re.I):
                return value
    return ""


def chart_topic(slide,root, units, cx,cy, deck_num):
    s = " ".join(normalize(t) for t in slide["text"][:16] if pure_label(normalize(t)))
    first = chart_title(slide)
    preferred = [i for i in CATEGORIES if i[0].endswith("SWOT")]
    for category,description,pattern in preferred+CATEGORIES:
        if re.search(pattern,first+" "+s,re.I):
            return category,description
    objects = Counter(c.tag.rsplit("}",1)[-1] for c in root.iter() if isinstance(c.tag,str))
    presets = Counter(d.get("prst","").lower() for d in root.iter(tag("a","prstGeom")))
    shapes = len(units)
    pct = len(re.findall(r"\d{1,3}\s*%",s))
    arrow_count = sum(v for k,v in presets.items() if "arrow" in k or "chevron" in k)
    circular = sum(v for k,v in presets.items() if k in {"ellipse","donut","arc","pie","blockarc"})
    if objects["chart"] or objects["chartSpace"]:
        return "数据可视化/原生图表","原生数据图表"
    if pct >= 2:
        return ("数据可视化/占比对比","百分比指标对比") if circular>=2 else ("数据可视化/指标卡组","数据指标组合")
    if circular >= 4 and arrow_count >= 2:
        return "流程与步骤/循环闭环","循环式流程"
    if arrow_count >= 2 or objects["cxnSp"] >= 7:
        return "流程与步骤/工作流程","分步流程关系"
    if objects["pic"]>=3 and 2<=shapes<=49:
        return "版面组件/多图卡片","图文卡片组合"
    if circular>=4 and 13<=shapes<60:
        return "逻辑结构/圆形关系","圆形节点关系"
    if objects["tbl"]:
        return "数据可视化/表格版面","可编辑数据表格"
    if deck_num==4:
        return "版面组件/功能清单","清单与页面排版"
    if deck_num==11:
        return "人物与团队/人物信息图","人物主题信息图"
    if deck_num==20:
        return "商务分析/商务模型与图解","商务模型图解"
    if deck_num in {17,24} or presets["cube"] or presets["can"]>=3:
        return "教学与说明/立体信息图","立体信息图"
    if len(re.findall(r"(?<!\d)0[1-9](?!\d)",s))>=3:
        return "版面组件/功能清单","并列模块与步骤"
    return "版面组件/图文信息块","图文说明组合"


def icon_topic(deck, page, box, cx, cy, group):
    if deck == 1:
        row = min(7,max(0,round(((box[1]+box[3])/(2*cy)-.09)/.115)))
        row_names = [("数据财务/统计图表","财务和数据"),
                     ("商务办公/团队组织","团队和人物"),
                     ("商务办公/流程协作","奖项与任务"),
                     ("科技产品/设备终端","平台和设备"),
                     ("商务办公/会议沟通","通信与云端"),
                     ("导航操作/状态提醒","状态与操作"),
                     ("商务办公/文件文档","文件与交通"),
                     ("生活媒体/天气自然","自然和生活")]
        return row_names[row]
    base=ICON_PAGE_LABELS[deck][page]
    if deck in {21,22,23}:
        txt=" ".join(texts(n.node) for n in group)
        if re.search(r"\b(24|48)\b",txt):
            return "导航操作/状态提醒","标签和时间标记"
    return base


def generic_name(source, page, serial_no=None):
    m=re.search(r"系列\((\d+)\)",source)
    short="系列"+m[1] if m else ("矢量图标库" if "1000+" in source else
         "灰色图标" if "420" in source else "纯黑UI" if "纯黑" in source else
         "彩色商务" if "商务类矢量" in source else "扁平常用" if "扁平" in source else "备用图标")
    return f"{short} · 第{page:02}页" + (f" · {serial_no:02}" if serial_no else "")


class Catalog:
    def __init__(self, archive):
        self.archive = archive
        self.assets=[]
        self.categories=[{"Id":UNSORTED,"Parent":None,"Name":"未分类"}]
        self.catpaths={}
        self.summary=defaultdict(Counter)
        self.geom_seen={}
        self.icon_masks=[]
        self.icon_record={}
        self.chart_masks={}
        self.notes=[]
        self.thumbnail_samples=defaultdict(list)

    def cat(self,path):
        if path not in self.catpaths:
            before,s,name=path.rpartition("/")
            parent=self.cat(before) if s else None
            prefix=UUID(parent).hex if parent else "root"
            ident=str(UUID(bytes_le=sha256(f"IconShapes.Category.v1/preset:{prefix}/{name}".encode()).digest()[:16]))
            self.catpaths[path]=ident
            self.categories.append({"Id":ident,"Parent":parent,"Name":name})
        return self.catpaths[path]

    def zipwrite(self,key,data):
        entry=ZipInfo(key)
        entry.compress_type=ZIP_DEFLATED
        self.archive.writestr(entry,data,compresslevel=5)

    def add(self, deck, page, label, category, kind, payload, thumbnail, idx=None, ext=".pptx", extra=""):
        generic=generic_name(deck["name"],page,idx)
        name=label+" · "+generic
        ident=uuid5(ASSET_NS,f'{deck["name"]}\n{page}\n{idx or 0}\n{kind}')
        asset={"Id":str(ident),"Name":name,"CategoryId":self.cat(category),
               "Tags":",".join([label,*category.split("/"),"模板精选",deck["name"],f"第{page}页",extra]),
               "Kind":kind,"Extension":ext,"BuiltIn":True,"Version":1}
        self.assets.append(asset)
        self.zipwrite(ident.hex+"/asset"+ext,payload)
        self.zipwrite(ident.hex+"/preview.png",thumbnail_png(thumbnail))
        self.summary[deck["index"]]["icons" if kind==0 else "slides" if kind==3 else "groups"]+=1
        if len(self.thumbnail_samples[deck["index"]]) < 14:
            self.thumbnail_samples[deck["index"]].append((str(ident), name,category))
        return str(ident)

    def duplicate_icon(self, signature, shape, topic, single, deck_index):
        if signature and signature in self.geom_seen:
            prior = self.geom_seen[signature]
            if isinstance(prior,np.ndarray) and np.count_nonzero(prior!=shape) <= max(12, round(shape.sum()*.20)):
                return "geometry"
        packed=np.packbits(shape).tobytes()
        if single and packed in self.icon_record:
            return "silhouette"
        # A conservative mask check catches same-deck recolors caused by rendering
        # and sub-pixel alignment. Keep materially different silhouettes.
        if single:
            ink=int(shape.sum())
            for other,k,origin,count in self.icon_masks[-1400:]:
                if origin!=deck_index and k!=topic:
                    continue
                if abs(ink-count)>min(15,max(5,ink//10)):
                    continue
                diff=int(np.count_nonzero(other!=shape))
                if diff<=max(5, round(ink*.041)):
                    return "color variant"
        if signature:
            self.geom_seen[signature]=shape
        if single:
            self.icon_record[packed]=True
            self.icon_masks.append((shape,topic,deck_index,int(shape.sum())))
        return None

    def duplicate_chart(self, signature, image, meta, page, label, semantic):
        if signature and signature in self.geom_seen:
            return "geometry"
        mask=image_signature(image)
        i=meta["index"]
        indices=[i]
        if i in (3,5,9):
            indices += [k for k in (3,5,9) if k!=i]
        candidates=[]
        for k in indices:
            vals=self.chart_masks.get(k,[])
            if k in (3,5) and i in (3,5):
                vals=[v for v in vals if abs(v[0]-page)<=5] if k!=i else vals[-18:]
            elif k==i:
                vals=vals[-28:]
            candidates.extend(vals)
        for other_page,old_mask,old_label,old_sem in candidates:
            if semantic and old_sem and semantic!=old_sem:
                continue
            if not np.any(mask) or not np.any(old_mask):
                continue
            overlap=np.count_nonzero(mask & old_mask) / max(1,np.count_nonzero(mask | old_mask))
            if overlap >= .905 or (overlap >= .86 and label==old_label and semantic==old_sem and abs(page-other_page)<=2):
                return "color variant"
        if signature:
            self.geom_seen[signature]=True
        self.chart_masks.setdefault(i,[]).append((page,mask,label,semantic))
        return None


def from_page_png(root,deck_num,page):
    paths=root/f'D{deck_num:02}'
    return next((path for path in [paths/f'slide-{page:0{n}}.png' for n in range(1,5)] if path.exists()),None)


RASTER_LABELS = [
    "卡车|飞机|轮船|轿车|叉车|圆饼|胡萝卜|梨|量杯|交通信号灯",
    "刷子|锤子|选框|乒乓球拍|冰鞋|保龄球|树叶|书本|餐盘|网络节点",
    "灯泡|跷跷板|游乐设施|婴儿|泰迪熊|雨伞|盾牌|钥匙孔|树木|太阳",
    "文件|打印机|眼睛|月相|仪表盘|云端打印|温度计|计时图形|奖牌|舵轮",
    "游戏摇杆|盾牌图形|泳圈|门|照片证件|身份卡|耳机|客服|机器人|手势",
    "钻石|雪花|盆栽|购物篮|信用卡|钱包|天平|钞票|趋势图|餐具",
    "披萨|面包|熟食|糖果|甜甜圈|三明治|饼干|咖啡杯|红酒杯|酒瓶",
    "手机消息|座机|相机|信号|云服务器|听筒|收音机|吉他|键盘|摄像机",
    "旋转|选择|矢量路径|购物袋|行李箱|帽子|房屋|分子|秒表|月亮",
    "风车|窗格|信箱|起重机|加油机|微生物|爱心|牙齿|胶囊|创可贴",
]
RASTER_CATEGORIES = [
    "地图交通/出行运输", "生活媒体/生活通用", "生活媒体/天气自然", "商务办公/文件文档",
    "商务办公/会议沟通", "行业场景/零售商业", "生活媒体/餐饮住宿",
    "生活媒体/图片音视频", "导航操作/界面线性", "行业场景/医疗健康",
]


def raster_sheet(catalog,deck,slide,page):
    # This source page is a single pasted bitmap, with ten rows and ten columns
    # of badges. Isolate each badge as a PNG, preserving its original pixels.
    img=page
    x1,x2,y1,y2=.261,.738,.076,.921
    count=0
    for row in range(10):
        for col in range(10):
            xl=(x1+(x2-x1)*col/10)*img.width
            xr=(x1+(x2-x1)*(col+1)/10)*img.width
            yt=(y1+(y2-y1)*row/10)*img.height
            yb=(y1+(y2-y1)*(row+1)/10)*img.height
            tile=img.crop(tuple(round(x) for x in (xl,yt,xr,yb)))
            shot,mask=icon_preview(tile)
            if shot is not None and not catalog.duplicate_icon("",mask,"多彩徽标",True,deck["index"]):
                count+=1
                name=RASTER_LABELS[row].split("|")[col]+"徽标"
                category=RASTER_CATEGORIES[row] if not (row==0 and 5<=col<=8) else "生活媒体/餐饮住宿"
                catalog.add(deck,slide["num"],name,"图标/"+category,0,png(shot),shot,
                            idx=row*10+col+1,ext=".png",extra="原稿为位图")
    return count


def icon_page(catalog,deck,slide,original,units,page,source):
    cx,cy=deck["cx"],deck["cy"]
    num=slide["num"]
    if deck["index"]==2 and num==6 and len(units)==1 and local(units[0].node)=="pic":
        return raster_sheet(catalog,deck,slide,page)
    found=grouped_icon_units(units,cx,cy,large=deck["index"]==23 and num==8)
    count=0
    for idx,(group,box) in enumerate(found,1):
        category,label=icon_topic(deck["index"],num,box,cx,cy,group)
        if not group or any(MARK.search(texts(u.node)) for u in group):
            continue
        shot,mask=icon_preview(crop(page,box,cx,cy,4))
        if shot is None:
            catalog.summary[deck["index"]]["empty fragments"]+=1
            continue
        sig=vector_signature(group,box,"")
        why=catalog.duplicate_icon(sig,mask,label,len(group)==1 or deck["index"]==22,deck["index"])
        if why:
            catalog.summary[deck["index"]]["duplicates"]+=1
            continue
        w,h=size(box)
        x,y=box[:2]
        endx,endy=DEFAULT_PARK
        zoom=1200000/max(w,h)
        extra=(zoom,zoom,(endx-w*zoom)/2-x*zoom,(endy-h*zoom)/2-y*zoom)
        native=wrap_icon(group, box, extra)
        data=build(source,slide["part"],original,native,endx,endy)
        catalog.add(deck,num,label,"图标/"+category,0,data,shot,idx=idx,
                    extra="可编辑矢量" if all(local(u.node)!="pic" for u in group) else "含原图")
        count+=1
    if not count and len(found)>8:
        catalog.notes.append(f'全部为重复图标：{deck["name"]} 第 {num} 页')
    return count


def diagram_page(catalog,deck,slide,original,units,page,source):
    cx,cy=deck["cx"],deck["cy"]
    objects=[u for u in units if public_body(u,cx,cy)]
    if not objects:
        return 0
    box=union(u.box for u in objects)
    if min(size(box)) < min(cx,cy)*.025:
        return 0
    result=crop(page,box,cx,cy,9)
    if min(result.size)<2:
        return 0
    result.thumbnail((440,275),Image.Resampling.LANCZOS)
    semantic=normalize(MARK.sub("", " ".join(t for t in slide["text"] if pure_label(t))))[:430]
    category,label=chart_topic(slide,original,objects,cx,cy,deck["index"])
    informative=chart_title(slide)
    if informative and len(informative)<=38 and not BOILER.search(informative):
        label=informative
    if catalog.duplicate_chart(vector_signature(objects,box,semantic),result,deck,slide["num"],label,semantic):
        catalog.summary[deck["index"]]["duplicates"]+=1
        return 0
    colors=np.asarray(page.convert("RGB").resize((18,12)),dtype=np.int16)
    edges=np.asarray([colors[1,1],colors[1,-2],colors[-2,1],colors[-2,-2]])
    shade=float(np.median(edges @ np.array([.21,.72,.07])))
    dark=shade<96
    # Dark designs are kept as slides to carry the necessary background. Other
    # pages are pasteable editable groups without the theme's advertising chrome.
    native=[edit_copy(materialize(u)) for u in objects]
    canvas_rgb = tuple(int(v) for v in np.median(edges,axis=0))
    data=build(source,slide["part"],original,native,cx,cy,include_bg=dark, fallback_bg=canvas_rgb)
    if dark:
        leaf=category.split("/",1)[-1]
        category="整页/深色信息页/"+leaf
        kind=3
    else:
        category="组图/"+category
        kind=2
    catalog.add(deck,slide["num"],label,category,kind,data,result,extra="原生图文"+(","+informative if informative else ""))
    return 1


def compare_chart_editions(thumbs, selected):
    """Match the recolored 200-diagram editions using the inner graphic geometry."""
    if not {3,5}.issubset({d["index"] for d in selected}):
        return {}
    def keys(index):
        paths = sorted((thumbs / f"D{index:02}").glob("*.png"))
        result = []
        for path in paths:
            with Image.open(path) as page:
                w,h=page.size
                graphic = page.convert("RGB").crop((round(.025*w),round(.105*h),round(.975*w),round(.890*h)))
                data=np.asarray(graphic.resize((112,78)), dtype=np.float32)
                boundary=np.max(np.abs(data-gaussian_filter(data,(1,1,0))),axis=2)
                edge=gaussian_filter(np.clip(boundary/12,0,1),.65).ravel()
                result.append(edge / max(np.linalg.norm(edge),1e-8))
        return np.array(result)
    older,newer=keys(3),keys(5)
    if not older.size or not newer.size:
        return {}
    score=older@newer.T
    matches={}
    for i,row in enumerate(score):
        order=row.argsort()
        j=order[-1]
        if row[j] >= .9 and row[j]-row[order[-2]] >= .08 and score[:,j].argmax()==i:
            matches[i+1]=int(j+1)
    return matches


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("inventory",type=Path)
    p.add_argument("thumbs",type=Path)
    p.add_argument("output",type=Path)
    p.add_argument("--report",type=Path,default=Path("import-report.json"))
    p.add_argument("--only",type=int,nargs="+")
    args=p.parse_args()
    info=json.loads(args.inventory.read_text())
    selected=[d for d in info if not args.only or d["index"] in args.only]
    edition_variants=compare_chart_editions(args.thumbs,selected)
    with ZipFile(args.output,"w") as archive:
        catalog=Catalog(archive)
        for deck in selected:
            ix=deck["index"]
            source=SourceDeck(deck["path"])
            for sd in deck["slides"]:
                page_idx=sd["num"]
                if ix==3 and page_idx in edition_variants:
                    catalog.summary[ix]["merged recolors"]+=1
                    continue
                map_=args.thumbs
                pngfile=from_page_png(map_,ix,page_idx)
                if pngfile is None:
                    catalog.summary[ix]["no thumbnail"]+=1
                    continue
                if page_idx in SKIP.get(ix,set()) or any(ADS.search(t) for t in sd["text"][:4]):
                    catalog.summary[ix]["front or promotion"]+=1
                    continue
                raw=source.source_xml(sd["part"])
                tree=raw.find("p:cSld/p:spTree",NS)
                if tree is None:
                    catalog.summary[ix]["no objects"]+=1
                    continue
                items=top_units(tree,deck["cx"],deck["cy"],ix in ICON_SHEETS)
                with Image.open(pngfile) as page:
                    if ix in ICON_SHEETS:
                        total=icon_page(catalog,deck,sd,raw,items,page,source)
                    else:
                        total=diagram_page(catalog,deck,sd,raw,items,page,source)
                    if total==0:
                        catalog.summary[ix]["not accepted pages"]+=1
            print(f'D{ix:02}',deck["name"],dict(catalog.summary[ix]),flush=True)
            if source.damaged:
                catalog.notes.append(deck["name"]+": "+", ".join(sorted(source.damaged)))
            source.close()
        catalog.zipwrite("catalog.json",json.dumps({"Schema":2,
            "CategoryTree":catalog.categories,"Assets":catalog.assets},ensure_ascii=False,separators=(",",":")).encode())
        args.report.write_text(json.dumps({"counts":catalog.summary,"samples":catalog.thumbnail_samples,
            "notes":catalog.notes,"assets":len(catalog.assets),"editionVariants":edition_variants},ensure_ascii=False,indent=2))
        print("Total",len(catalog.assets),Counter(asset["Kind"] for asset in catalog.assets))
if __name__=="__main__":
    main()
