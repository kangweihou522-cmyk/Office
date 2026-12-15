# 科研、动物、旗帜和日常物品图标

图标形状系列 v1.4.0 在原素材库中加入 **1,000 个 SVG 图标**。首次打开素材库会自动加载，原素材和个人收藏会保留。点击右上「⋯ → 查看新增图标」，或搜索「细胞学」「组织学」「饲料科学」「生物学」「生信」「医学」「动物科学」「国旗」「日常物品」。可以同时按类型和侧栏分类树筛选。

- [分类及图标名录](./inventory.md)
- [授权和来源](./SCIENCE-NOTICES.md)
- [图标预览](../docs/science-icons.png)
- [单独下载素材包](https://raw.githubusercontent.com/kangweihou522-cmyk/Office/main/ppt-addin/science/ScienceLibrary.zip)，在插件里选择「导入整库并合并」。

## 内容来源

专业图示结合 Bioicons 与原创示意，涵盖细胞器、分裂期、基本组织、饲料原料和形态、组学数据图、人体器官和动物学。饲料包材、质量检测、生产设备等用自制图标补齐。国旗和地区旗帜保留源文件的构图与比例。日常图标按实物筛选，排除了原库已知同名项，并保留适合浏览的代表画法。

## 重打包

构建 Windows 安装包时直接使用 `ScienceLibrary.zip`。更新时使用 lxml、CairoSVG 和 Pillow，准备以下目录放在同一父目录。源 SVG 作者与许可会写入各文件的 metadata。

| 输入目录 | 上游版本 |
| --- | --- |
| `bioicons` | duerrsimon/bioicons 的 `30f1dd71314bf99d22668318769e5f91834660ee` |
| `country-flags` | hampusborgos/country-flags 的 `c09927e63705529bbf59ca6684cd9b23225dddad` |
| `openmoji` | 解压 `openmoji@17.0.0` 的 npm 嵌套包 |
| `mdi` | 解压 `@mdi/svg@7.4.47` 的 npm 嵌套包 |

在仓库根目录重建时运行：

```sh
python3 ppt-addin/science/pack_icons.py /path/to/sources ppt-addin/science/ScienceLibrary.zip \
  --report /path/to/report.json --existing ppt-addin/starter/StarterLibrary.zip ppt-addin/curated/CuratedLibrary.zip
```

源路径和图标 ID 用于跨设备去重。更新安装内置素材版本时请保留已发布图标的 ID。
