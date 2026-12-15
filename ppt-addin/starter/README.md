# 内置素材库

安装「图标形状系列」v1.2.0 之后，370 项内置素材会自动加入当前用户的素材库。点击侧栏的「内置素材」即可浏览。也可将单独的 [StarterLibrary.zip](https://raw.githubusercontent.com/kangweihou522-cmyk/Office/main/ppt-addin/starter/StarterLibrary.zip) 通过「导入整库并合并」加入现有库。

- [素材名录](./inventory.md)
- [组图、整页和版式示例](../docs/starter-examples.png)

SVG 使用 Lucide Static 1.92.0 中的图形，统一按主题配色，并提供中文名称和标签。[Lucide 和 Feather 授权说明](./LUCIDE-LICENSE.txt)

组图、形状、整页、版式、母版和模板由本项目配制。8 张宽屏背景使用生成图像的独立裁切。整页和模板中的指标是示例，可在原生文本框中修改。

## 重新打包内置素材

安装包构建直接嵌入已提交的 `StarterLibrary.zip`，无需重新生成素材。更新素材时，使用包含 `@oai/artifact-tool` 的 Node 运行时执行 `build-decks.mjs OUTPUT_DIRECTORY`，再用安装了 CairoSVG 和 Pillow 的 Python 执行：

```sh
python3 pack-library.py /path/to/lucide-static/icons OUTPUT_DIRECTORY
```

Lucide 图标输入来自 `npm pack lucide-static@1.92.0`。构建工具会检查每个 PPTX 的幻灯片和原生对象，版式索引从文件的母版关系读取。请保持已发布素材的标识和载荷稳定，以便设备间按 ID 合并。新增素材版本需要同时更新 `StarterContent.cs` 与素材包的版本值。
