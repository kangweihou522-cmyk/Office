using System;
using System.Collections.Generic;
using System.Linq;

namespace IconShapes
{
    internal static class CategoryPresets
    {
        private static readonly string[] KindNames = { "图标", "形状", "组图", "整页", "版式", "母版", "背景", "模板" };

        // Each row is a type, a common category and its narrower categories.
        private static readonly string[] Paths =
        {
            "图标|商务办公|文件文档|流程协作|会议沟通|时间日程|团队组织",
            "图标|数据财务|统计图表|金融支付|预算成本|增长趋势|报表指标",
            "图标|导航操作|方向箭头|增删编辑|筛选搜索|状态提醒|播放控制",
            "图标|科技产品|设备终端|软件应用|网络云端|安全权限|人工智能",
            "图标|地图交通|地点定位|行政区域|出行运输|物流配送",
            "图标|行业场景|教育校园|医疗健康|制造工程|零售商业|能源环境",
            "图标|生活媒体|人物表情|餐饮住宿|运动休闲|图片音视频|社交互动",
            "图标|品牌标识|标志徽章|社交平台|认证标识|行业符号",

            "形状|基础几何|矩形圆角|圆形椭圆|三角多边形|线条边框",
            "形状|箭头连接|单向双向|转折回环|连接线|指示标记",
            "形状|流程图元|起止节点|处理步骤|判断分支|输入输出",
            "形状|标注装饰|对话气泡|角标徽章|序号圆点|分割线",
            "形状|数据组件|柱条进度|比例圆环|刻度仪表|数字卡片",
            "形状|信息容器|卡片框|标题条|图片框|文字底板",
            "形状|自由图形|抽象曲线|不规则轮廓|自绘路径|拼接模块",

            "组图|数据可视化|指标卡组|占比对比|趋势看板|排名榜单",
            "组图|流程与步骤|时间轴|工作流程|阶段路线图|循环闭环",
            "组图|逻辑结构|组织架构|树状层级|矩阵象限|金字塔",
            "组图|商务分析|SWOT|商业模式|市场分析|产品对比",
            "组图|地图与区域|全国分布|区域高亮|门店点位|路线示意",
            "组图|人物与团队|团队介绍|人物时间线|人员分工|角色卡片",
            "组图|版面组件|多图卡片|图文信息块|功能清单|标签组合",
            "组图|教学与说明|原理示意|前后对照|步骤演示|案例拆解",

            "整页|开场收尾|封面|目录|章节过渡|致谢|联系页",
            "整页|汇报正文|目标与范围|工作进度|行动计划|成果总结",
            "整页|图表展示|指标总览|趋势分析|对比分析|区域分布",
            "整页|产品与案例|产品介绍|功能亮点|应用场景|案例展示",
            "整页|公司与团队|公司简介|组织架构|团队介绍|合作伙伴",
            "整页|培训互动|课程导入|知识讲解|练习问答|课后回顾",
            "整页|提案路演|问题陈述|解决方案|价值主张|费用报价",

            "版式|标题结构|封面大标题|章节标题|标题与副标题",
            "版式|单栏内容|标题与正文|全宽图表|大图与说明",
            "版式|双栏内容|左图右文|左文右图|双栏对比|主栏与侧注",
            "版式|多栏网格|三列卡片|四象限|多图画廊|数据看板",
            "版式|特殊排版|全屏图片|无标题空白|时间轴页|引言页",
            "版式|页脚页眉|页码版式|标志与页脚|来源与备注",

            "母版|商务通用|白底简约|深色商务|咨询报告|年度汇报",
            "母版|企业品牌|品牌标准色|标志与页脚|产品线|对外提案",
            "母版|教育学术|课堂课件|学术答辩|研究报告|校园活动",
            "母版|产品科技|产品发布|技术说明|开发者演讲|数据看板",
            "母版|行业主题|医疗健康|金融服务|工程制造|政府公共",
            "母版|活动展示|会议论坛|培训活动|展会路演|节日活动",

            "背景|纯色底|白色浅灰|深色黑灰|品牌主色|低饱和色",
            "背景|渐变底|线性渐变|径向渐变|双色过渡|柔和彩雾",
            "背景|几何纹理|点阵网格|线条波纹|抽象几何|纸张肌理",
            "背景|摄影场景|城市建筑|自然风光|办公室|科技实验",
            "背景|功能底图|地图轮廓|数据网格|留白分区|深色投影",
            "背景|季节与活动|节日主题|发布会|会议会场|校园活动",

            "模板|汇报总结|周报月报|季度复盘|年度总结|述职汇报",
            "模板|商务提案|项目方案|营销策划|投标方案|合作洽谈",
            "模板|项目管理|启动会|进度汇报|风险评审|验收复盘",
            "模板|产品运营|产品介绍|功能发布|运营分析|用户研究",
            "模板|品牌与路演|公司介绍|融资路演|品牌手册|招商推介",
            "模板|教育学术|课堂课件|课程培训|毕业答辩|学术报告",
            "模板|财务数据|预算汇报|经营分析|指标看板|市场调研",
            "模板|会议活动|会议议程|论坛演讲|活动策划|团队分享"
        };

        public static string Name(AssetKind kind) => KindNames[(int)kind];

        public static Guid ForKind(Catalog catalog, AssetKind kind)
        {
            return catalog.Categories.FirstOrDefault(node => node.Parent == null && node.Name == Name(kind))?.Id
                ?? Category.Unsorted;
        }

        public static void AddTo(Catalog catalog)
        {
            var nodes = new Dictionary<(Guid?, string), Category>();
            foreach (var node in catalog.Categories)
                nodes.Add((node.Parent, node.Name), node);

            foreach (var row in Paths)
            {
                var names = row.Split('|');
                var root = FindOrAdd(catalog, nodes, null, names[0]);
                var branch = FindOrAdd(catalog, nodes, root, names[1]);
                for (var i = 2; i < names.Length; i++) FindOrAdd(catalog, nodes, branch, names[i]);
            }
        }

        private static Guid FindOrAdd(Catalog catalog, Dictionary<(Guid?, string), Category> nodes, Guid? parent, string name)
        {
            var key = (parent, name);
            if (nodes.TryGetValue(key, out var existing)) return existing.Id;
            var node = new Category
            {
                Id = CategoryTree.StableId("preset:" + (parent?.ToString("N") ?? "root") + "/" + name),
                Parent = parent,
                Name = name
            };
            catalog.Categories.Add(node);
            nodes.Add(key, node);
            return node.Id;
        }
    }
}
