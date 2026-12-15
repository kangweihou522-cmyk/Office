# 模板精选

这个目录包含从用户提供的 24 份原始演示文稿中提取和整理的素材。新版插件会在安装后首次打开素材库时载入这一批素材，原有预置素材和个人收藏会保留。打开右侧窗格的「⋯ → 查看模板精选」可集中浏览，也可按分类、原文件名或页码搜索。

- [分类、来源及数量](./inventory.md)
- [精选缩略图](../docs/curated-examples.png)
- [单独下载模板精选素材库](https://raw.githubusercontent.com/kangweihou522-cmyk/Office/main/ppt-addin/curated/CuratedLibrary.zip)。在插件里选择「导入整库并合并」可把它加入现有库。此压缩素材包需要 1.3.0 或更新的插件。

## 收录方式

- 网格样式的图标页拆分为单件，原来属于同一图标的多零件保留为可编辑组图。原稿里只有图片的徽标按 PNG 收录，含原图的图表仍保留图片。
- 流程、关系、对比、指标、数据图表等按完整图示收录。依赖深色底的图示按整页保存，便于保留对比度。
- 识别两套版面高度相似的 200 图表系列，选择版面结构相同的代表版本。独立图标的去重结合形状和轮廓，内部图案不同的徽标可以共存。
- 跳过推广、封面及无独立对象的页，移除模板导航、空标题、纯链接及可识别的推广文案。不保留动画、视频、音频、用于放映的交互和外部链接。
- 保留源配色、几何、文字和可用的原生图表数据。长期显示效果受本机字体和 Office 版本影响。每项素材可从标签追溯源文件与页码。

原始素材来自用户提供的文件，用户已确认可随原 GitHub 项目公开分发。原稿中出现的清风素材、锐普、ThemeGallery、GK design、Youka、逍遥资料等来源标识不代表本项目创作了原稿。原始整份演示文稿未随插件发布。

## 重建

构建 Windows 安装包时会直接嵌入整理后的 `CuratedLibrary.zip`。重建素材库需要用户提供的原文件、LibreOffice、Poppler，以及 Python 的 lxml、Pillow、NumPy、SciPy。请先将要处理的文件按来源清单编号，用 LibreOffice 转换旧版 `.ppt`，为每个文件生成逐页 PNG。索引中的页序、页尺寸和关系目标应以实际 PowerPoint 文件为准。

```sh
python3 extract_library.py inventory.json thumbs CuratedPortable.zip --report extraction-report.json
python3 compact_library.py CuratedPortable.zip CuratedLibrary.zip
python3 verify_library.py CuratedLibrary.zip
```

`inventory.json` 为原文件列表，各项含 `index`、`name`、`path`、`cx`、`cy` 和 `slides`；每页含 `num`、`part`、`text`。预览按 `thumbs/Dnn/slide-页码.png` 排列。文件编号与 [来源清单](./inventory.md) 一致。未收录的页和损坏部件会记录在报告中。安装压缩包只保存一份相同的 PowerPoint 部件，插件载入时会为每件素材复原独立的 PPTX。个人素材备份仍按原来的 ZIP 方式保存。
