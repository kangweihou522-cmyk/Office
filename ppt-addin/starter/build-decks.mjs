import fs from "node:fs/promises";
import path from "node:path";
import { Presentation, PresentationFile } from "@oai/artifact-tool";

const output = process.argv[2];
if (!output) throw new Error("Usage: node build-decks.mjs OUTPUT_DIRECTORY");
await fs.mkdir(output, { recursive: true });
const W = 1280;
const H = 720;
const font = "Noto Sans CJK SC";
const noLine = { style: "solid", fill: "none", width: 0 };
const white = "#FFFFFF";
const palettes = [
  { name: "澄蓝", ink: "#122B49", sub: "#445A73", accent: "#2358A8", pale: "#EAF2FF", paper: "#F9FBFF" },
  { name: "松绿", ink: "#163D35", sub: "#41645C", accent: "#087967", pale: "#E9F5F1", paper: "#F7FBF9" },
  { name: "砂金", ink: "#412B20", sub: "#5D493E", accent: "#935120", pale: "#FAEFE2", paper: "#FFFBF5" },
  { name: "夜蓝", ink: "#F0F5FF", sub: "#B9CEE9", accent: "#85B8FF", pale: "#1A3659", paper: "#10243D" }
];
const index = [];

function deck() {
  return Presentation.create({ slideSize: { width: W, height: H } });
}
function position(left, top, width, height) {
  return { left, top, width, height };
}
function shape(slide, name, geometry, x, y, w, h, fill, stroke = "none", width = 0) {
  return slide.shapes.add({
    name, geometry, position: position(x, y, w, h), fill,
    line: { style: "solid", fill: stroke, width }
  });
}
function text(slide, value, x, y, w, h, p, size = 30, bold = false, color = p.ink, alignment = "left") {
  const box = slide.shapes.add({
    name: value, geometry: "textbox", position: position(x, y, w, h), fill: "none", line: noLine
  });
  box.text = value;
  box.text.style = { typeface: font, fontSize: size, bold, color, alignment, insets: 0 };
  return box;
}
function rule(slide, x, y, w, h, color) {
  shape(slide, "分隔线", "rect", x, y, w, h, color);
}
function title(slide, label, p, sub) {
  text(slide, label, 82, 65, 1116, 66, p, 49, true);
  if (sub) text(slide, sub, 84, 144, 1112, 41, p, 24, false, p.sub);
  rule(slide, 84, 202, 1112, 2, p.accent);
}
function newSlide(pres, palette, layout) {
  const slide = pres.slides.add(layout ? { layoutId: layout.id } : undefined);
  slide.background.fill = palette.paper;
  return slide;
}
async function save(id, name, kind, cat, tags, pres, { layoutIndex = 0, crop } = {}) {
  const preview = await pres.export({ slide: pres.slides.items[0], format: "png", scale: 0.6 });
  await fs.writeFile(path.join(output, id + ".png"), new Uint8Array(await preview.arrayBuffer()));
  const file = await PresentationFile.exportPptx(pres);
  await file.save(path.join(output, id + ".pptx"));
  index.push({ id, name, kind, cat, tags, layoutIndex, crop });
}

const shapes = [
  ["圆角卡片底板", "roundRect", "基础几何/矩形圆角", 260, 132],
  ["横向描边外框", "rect", "基础几何/线条边框", 250, 120, true],
  ["实心椭圆", "ellipse", "基础几何/圆形椭圆", 220, 120],
  ["空心圆形", "ellipse", "基础几何/圆形椭圆", 140, 140, true],
  ["菱形判断节点", "diamond", "流程图元/判断分支", 212, 140],
  ["平行四边形输入框", "parallelogram", "流程图元/输入输出", 236, 125],
  ["六边形处理节点", "hexagon", "流程图元/处理步骤", 218, 132],
  ["胶囊起止节点", "flowChartTerminator", "流程图元/起止节点", 240, 104],
  ["右向实心箭头", "rightArrow", "箭头连接/单向双向", 250, 110],
  ["双向箭头", "leftRightArrow", "箭头连接/单向双向", 250, 110],
  ["向下指示箭头", "downArrow", "箭头连接/指示标记", 128, 152],
  ["环形回转箭头", "circularArrow", "箭头连接/转折回环", 144, 144],
  ["步骤尖角", "chevron", "箭头连接/指示标记", 196, 110],
  ["圆角对话标注", "wedgeRoundRectCallout", "标注装饰/对话气泡", 220, 132],
  ["五角星徽章", "star5", "标注装饰/角标徽章", 144, 144],
  ["丝带标记", "ribbon", "标注装饰/角标徽章", 240, 112],
  ["对称方括号", "bracketPair", "基础几何/线条边框", 180, 115, true],
  ["上方三角形", "triangle", "基础几何/三角多边形", 146, 137],
  ["平顶梯形", "trapezoid", "基础几何/三角多边形", 212, 127],
  ["进度比例圆环", "donut", "数据组件/比例圆环", 152, 152],
  ["文件页签", "plaqueTabs", "信息容器/标题条", 220, 124],
  ["纸页文档", "flowChartDocument", "信息容器/文字底板", 187, 128]
];
for (const [i, [name, geometry, category, width, height, outline]] of shapes.entries()) {
  const palette = palettes[i % 3];
  const pres = deck();
  const slide = newSlide(pres, palette);
  const x = (W - width) / 2, y = (H - height) / 2;
  shape(slide, name, geometry, x, y, width, height, outline ? "none" : palette.accent, outline ? palette.accent : "none", outline ? 4 : 0);
  await save("shape-" + geometry + "-" + i, name, "Shape", "形状/" + category,
    "原生形状," + geometry + "," + palette.name, pres, { crop: [x - 22, y - 22, width + 44, height + 65] });
}

function kpis(slide, p, labels, values) {
  const width = 1030 / labels.length;
  labels.forEach((label, i) => {
    const x = 132 + i * width;
    rule(slide, x, 286, 46, 5, p.accent);
    text(slide, values[i], x, 316, width - 16, 68, p, 54, true);
    text(slide, label, x, 398, width - 16, 45, p, 24, false, p.sub);
  });
}
function steps(slide, p, labels, notes, timeline = false) {
  const width = 1000 / labels.length;
  if (timeline) rule(slide, 148, 316, 1000 - width / 2, 3, p.accent);
  labels.forEach((label, i) => {
    const x = 140 + i * width;
    if (timeline) shape(slide, "里程碑", "ellipse", x, 308, 19, 19, p.accent);
    else shape(slide, "步骤编号底板", "ellipse", x, 276, 56, 56, p.accent);
    if (timeline) text(slide, String(i + 1).padStart(2, "0"), x, 264, 75, 36, p, 26, true, p.accent);
    else text(slide, String(i + 1), x, 289, 56, 30, p, 24, true, p.paper, "center");
    text(slide, label, x, 356, width - 16, 46, p, 28, true);
    if (notes) text(slide, notes[i], x, 410, width - 14, 58, p, 20, false, p.sub);
  });
}
function compare(slide, p, pairs) {
  const x = [145, 674];
  rule(slide, 632, 256, 2, 256, p.accent);
  pairs.forEach(([label, rows], i) => {
    text(slide, label, x[i], 261, 440, 53, p, 34, true);
    rows.forEach((value, k) => text(slide, value, x[i], 336 + k * 49, 435, 42, p, 24, false, p.sub));
  });
}
function bars(slide, p, labels, values) {
  labels.forEach((label, i) => {
    const y = 246 + i * 73;
    text(slide, label, 145, y, 175, 42, p, 24, true);
    rule(slide, 331, y + 8, 638, 23, p.pale);
    rule(slide, 331, y + 8, 6.38 * values[i], 23, p.accent);
    text(slide, values[i] + "%", 993, y - 2, 150, 40, p, 24, true);
  });
}
function matrix(slide, p, labels) {
  rule(slide, 140, 367, 1000, 2, p.accent);
  rule(slide, 634, 232, 2, 270, p.accent);
  labels.forEach(([a, b], i) => {
    const x = 150 + (i % 2) * 510, y = 263 + Math.floor(i / 2) * 139;
    text(slide, a, x, y, 460, 43, p, 32, true);
    text(slide, b, x, y + 52, 470, 38, p, 23, false, p.sub);
  });
}
function hierarchy(slide, p, top, children) {
  const gap = 1030 / children.length;
  text(slide, top, 385, 245, 510, 49, p, 34, true, p.accent, "center");
  const first = 129 + gap / 2, last = first + gap * (children.length - 1);
  rule(slide, 639, 303, 2, 37, p.accent);
  rule(slide, first, 339, last - first, 2, p.accent);
  children.forEach(([a, b], i) => {
    const x = 129 + gap * i;
    rule(slide, x + gap / 2, 340, 2, 28, p.accent);
    text(slide, a, x, 388, gap, 42, p, 29, true, p.ink, "center");
    text(slide, b, x, 443, gap, 38, p, 21, false, p.sub, "center");
  });
}

const groups = [
  ["五项百分比指标", "数据可视化/指标卡组", "指标,百分比", (s,p) => kpis(s,p,["进度","达成率","覆盖率","留存率","满意度"],["72%","86%","64%","79%","92%"])],
  ["三项核心指标", "数据可视化/指标卡组", "经营,KPI", (s,p) => kpis(s,p,["活跃用户","本月收入","续费率"],["12,680","¥86万","92%"])],
  ["四项运营指标", "数据可视化/指标卡组", "运营,KPI", (s,p) => kpis(s,p,["访问量","咨询量","签约数","转化率"],["8,100","440","76","17%"])],
  ["四项完成率", "数据可视化/占比对比", "比例,进度", (s,p) => bars(s,p,["销售","运营","交付","支持"],[82,67,91,73])],
  ["五渠道业务占比", "数据可视化/占比对比", "比例,排名", (s,p) => bars(s,p,["直销","经销","商城","活动","转介绍"],[37,25,18,12,8])],
  ["满意度对比", "数据可视化/排名榜单", "评分,排名", (s,p) => bars(s,p,["服务响应","问题解决","操作体验"],[94,87,76])],
  ["项目启动流程", "流程与步骤/工作流程", "流程,执行", (s,p) => steps(s,p,["确认范围","定负责人","排计划","启动执行"],["明确交付边界","确认审批关系","约定里程碑","开始跟踪进度"])],
  ["需求审核流程", "流程与步骤/工作流程", "审批,流程", (s,p) => steps(s,p,["提交","初审","评估","决策","跟踪"],["描述需求","判断完整性","核算影响","评定优先级","回访结果"])],
  ["服务交付流程", "流程与步骤/工作流程", "客户,交付", (s,p) => steps(s,p,["接单","方案确认","交付验收","售后回访"],["记录标准","核对工期","确认结果","收集反馈"])],
  ["半年路线图", "流程与步骤/阶段路线图", "路线图,阶段", (s,p) => steps(s,p,["一月","三月","五月","六月"],["需求梳理","样机测试","小范围试点","交付复盘"],true)],
  ["五个项目里程碑", "流程与步骤/时间轴", "时间轴,里程碑", (s,p) => steps(s,p,["立项","设计","试制","验证","发布"],["确定目标","细化方案","完成首版","修复问题","正式交付"],true)],
  ["季度关键节点", "流程与步骤/时间轴", "季度,时间轴", (s,p) => steps(s,p,["第一季度","第二季度","第三季度","第四季度"],["确定方向","验证方案","扩大范围","总结改进"],true)],
  ["组织部门架构", "逻辑结构/组织架构", "组织,汇报关系", (s,p) => hierarchy(s,p,"公司管理层",[["产品","路线规划"],["研发","设计实施"],["运营","增长管理"],["支持","服务保障"]])],
  ["项目责任层级", "逻辑结构/树状层级", "项目,分工", (s,p) => hierarchy(s,p,"项目负责人",[["技术负责人","方案实施"],["业务负责人","需求确认"],["交付负责人","质量验收"]])],
  ["产品能力组成", "逻辑结构/树状层级", "产品,架构", (s,p) => hierarchy(s,p,"产品平台",[["数据接入","来源统一"],["分析处理","口径统一"],["应用交付","按角色分发"]])],
  ["SWOT 分析四象限", "商务分析/SWOT", "分析,矩阵", (s,p) => matrix(s,p,[["优势","可复用的现有能力"],["劣势","当前能力或资源限制"],["机会","可关注的新需求"],["威胁","主要外部风险"]])],
  ["行动优先级矩阵", "逻辑结构/矩阵象限", "矩阵,优先级", (s,p) => matrix(s,p,[["优先推进","高影响、低投入"],["做投入评估","高影响、高投入"],["排期处理","低影响、低投入"],["暂缓执行","低影响、高投入"]])],
  ["风险分级矩阵", "逻辑结构/矩阵象限", "风险,矩阵", (s,p) => matrix(s,p,[["立即处置","高概率、严重影响"],["准备预案","低概率、严重影响"],["定期监控","高概率、有限影响"],["常规记录","低概率、有限影响"]])],
  ["两个方案对比", "商务分析/产品对比", "对比,方案", (s,p) => compare(s,p,[["方案 A",["适合短周期验证","优先使用现有能力","尽早收集反馈"]],["方案 B",["适合长期推广","前期需整合资源","上线后统一维护"]]])],
  ["实施前后对照", "教学与说明/前后对照", "对比,改善", (s,p) => compare(s,p,[["改善前",["人工记录多次","数据更新依赖邮件","协作状态不易查询"]],["改善后",["通过统一表单提交","数据同步更新","负责人可查询进度"]]])],
  ["问题和应对措施", "教学与说明/案例拆解", "问题,解决", (s,p) => compare(s,p,[["主要问题",["数据来自多个系统","口径核对耗时","更新频率不一致"]],["应对措施",["统一接入","建立指标字典","约定刷新频率"]]])],
  ["四个团队职责", "人物与团队/人员分工", "团队,分工", (s,p) => steps(s,p,["产品","设计","研发","支持"],["定义需求","验证体验","实现和维护","服务与反馈"])],
  ["用户访谈流程", "教学与说明/步骤演示", "用户研究,流程", (s,p) => steps(s,p,["招募","访谈","归纳","验证"],["定义招募条件","记录关键原话","整理共性问题","检查结论稳健性"])],
  ["目标与判定标准", "版面组件/图文信息块", "目标,标准", (s,p) => compare(s,p,[["目标",["减少重复录入","提高查找效率","缩短反馈周期"]],["验收标准",["一次提交即完成登记","可按元数据检索","异常可及时通知"]]])]
];
for (const [i, [name, category, tags, draw]] of groups.entries()) {
  const palette = palettes[i % 3], pres = deck(), slide = newSlide(pres, palette);
  draw(slide, palette);
  await save("group-" + i, name, "Group", "组图/" + category, tags + ",可编辑", pres,
    { crop: [112, 216, 1056, 372] });
}

function cover(slide, titleText, sub, p) {
  rule(slide, 88, 252, 84, 6, p.accent);
  text(slide, titleText, 88, 284, 1104, 104, p, 64, true);
  text(slide, sub, 92, 426, 1000, 60, p, 30, false, p.sub);
}
function list(slide, p, entries) {
  entries.forEach(([name, summary], i) => {
    const y = 248 + i * 110;
    text(slide, String(i + 1).padStart(2, "0"), 95, y, 105, 47, p, 32, true, p.accent);
    text(slide, name, 222, y, 295, 52, p, 31, true);
    text(slide, summary, 549, y + 4, 620, 46, p, 24, false, p.sub);
    if (i < entries.length - 1) rule(slide, 93, y + 78, 1088, 1, p.accent);
  });
}
const subjects = [
  ["项目启动", "商务提案/项目方案", ["项目背景","交付范围","协作安排","下一步"], ["当前需求和上下游关系","本期交付及验收边界","负责人及沟通方式","排期确认与开工准备"]],
  ["季度经营回顾", "汇报总结/季度复盘", ["本季重点","业务表现","问题分析","改进计划"], ["目标和经营侧重点","重要指标与差异","主要问题与影响","下季度工作安排"]],
  ["产品功能发布", "产品运营/功能发布", ["使用场景","主要功能","上线节奏","支持渠道"], ["目标用户与实际需求","本期能力和使用示例","发布节点及验证安排","反馈与协助方式"]],
  ["培训课程", "教育学术/课程培训", ["课程目标","教学内容","现场练习","课后回顾"], ["学员完成后应掌握的能力","讲解重点与先后顺序","独立练习和协作任务","要点总结与反馈"]],
  ["市场调研", "财务数据/市场调研", ["调研范围","主要发现","样本说明","下一轮验证"], ["问题、对象及调研范围","访谈和问卷中的共性","来源、时间及样本限制","补充验证和后续计划"]],
  ["项目验收复盘", "项目管理/验收复盘", ["交付成果","验收情况","改进项目","后续维护"], ["已完成的交付和文档","判定结果及剩余问题","原因分析和改进动作","维护安排与联系人"]],
  ["品牌提案", "品牌与路演/品牌手册", ["现有背景","传播主题","应用范围","交付规划"], ["品牌定位与受众","主题表述和传播要点","应用场景与材料","交付批次和评审方式"]],
  ["会议工作计划", "会议活动/会议议程", ["会议目标","议程安排","待决事项","责任分工"], ["需要达成的结果","各阶段时间与主持人","需提前备齐的材料","会后跟进行动"]]
];
for (const [i, [subject, branch, labels, notes]] of subjects.entries()) {
  const p = palettes[i % palettes.length];
  for (const [j, [name, category, render]] of [
    [subject + "封面", "开场收尾/封面", (s) => cover(s, subject, "填写部门或团队名称  /  日期", p)],
    [subject + "议程", "开场收尾/目录", (s) => {
      title(s, "议程", p, subject);
      list(s,p,labels.slice(0,4).map((label,k) => [label,notes[k]]));
    }],
    [subject + "总结与行动", "汇报正文/行动计划", (s) => {
      title(s, "总结与行动", p, subject);
      compare(s,p,[["本次确认",[labels[0],labels[1],"记录已达成的共识"]],
                   ["后续行动",[labels[2],labels[3],"填写负责人和截止日期"]]]);
    }]
  ].entries()) {
    const pres = deck();
    render(newSlide(pres, p));
    await save("slide-" + i + "-" + j, name, "Slide", "整页/" + category, subject + ",整页,宽屏", pres);
  }

  const pres = deck();
  cover(newSlide(pres, p), subject, "填写部门或团队名称  /  日期", p);
  let page = newSlide(pres, p);
  title(page, "议程", p, subject);
  list(page,p,labels.map((label,k) => [label,notes[k]]));
  page = newSlide(pres, p);
  title(page, labels[0], p, subject);
  text(page, notes[0], 85, 267, 1110, 70, p, 40, true);
  text(page, "补充必要背景、使用范围和相关依据。", 85, 395, 1100, 70, p, 30, false, p.sub);
  page = newSlide(pres, p);
  title(page, "工作安排", p, subject);
  steps(page,p,labels.slice(1),notes.slice(1),true);
  page = newSlide(pres, p);
  title(page, "待确认事项", p, subject);
  list(page,p,[["待定事宜","记录问题、选项和确认时间"],["行动安排","填写负责人和下一步交付"],["沟通方式","填写联系渠道和更新频率"]]);
  await save("template-" + i, subject + "模板", "Template", "模板/" + branch, subject + ",五页,可编辑", pres);
}

const layoutSets = [
  ["单栏标题正文", "单栏内容/标题与正文", [["body","正文",86,183,1108,440]]],
  ["左右双栏对比", "双栏内容/双栏对比", [["body","左栏",86,190,526,440],["body","右栏",668,190,526,440]]],
  ["左图右文版式", "双栏内容/左图右文", [["picture","图片",86,190,526,440],["body","正文",668,190,526,440]]],
  ["左文右图版式", "双栏内容/左文右图", [["body","正文",86,190,526,440],["picture","图片",668,190,526,440]]],
  ["三栏版式", "多栏网格/三列卡片", [["body","第一栏",86,190,342,440],["body","第二栏",469,190,342,440],["body","第三栏",852,190,342,440]]],
  ["四象限内容版式", "多栏网格/四象限", [["body","第一象限",86,190,526,205],["body","第二象限",668,190,526,205],["body","第三象限",86,425,526,205],["body","第四象限",668,425,526,205]]],
  ["标题与全宽图片", "单栏内容/大图与说明", [["picture","全宽图片",86,190,1108,440]]],
  ["标题与图表", "单栏内容/全宽图表", [["chart","图表",86,190,1108,440]]],
  ["标题与表格", "单栏内容/全宽图表", [["table","表格",86,190,1108,440]]],
  ["主栏和侧注", "双栏内容/主栏与侧注", [["body","主要内容",86,190,740,440],["body","相关说明",875,190,319,440]]]
];
function addLayout(pres, master, label, slots, p) {
  const layout = pres.layouts.add(label);
  layout.setParentLayoutId(master.id);
  layout.background.fill = p.paper;
  const fields = [["title","幻灯片标题",84,68,1112,80], ...slots];
  fields.forEach(([type,name,x,y,w,h], index) => {
    const placeholder = layout.placeholders.add({ type, index,
      text: name, geometry: "textbox", position: position(x,y,w,h),
      fill: "none", line: noLine });
    placeholder.text.style = { typeface: font, fontSize: type === "title" ? 48 : 25,
      bold: type === "title", color: p.ink, insets: type === "title" ? 0 : 24 };
  });
  return layout;
}
function layoutSample(pres, layout, titleText, fields, p) {
  const slide = newSlide(pres, p, layout);
  const actual = slide.placeholders.addFromLayout();
  for (const box of actual) {
    const isTitle = box.placeholder.type === "title";
    const slot = fields[box.placeholder.index - 1];
    box.text = isTitle ? titleText : slot?.[1] ?? "内容";
    if (!isTitle) {
      box.fill = p.pale;
      box.line = { style: "dash", fill: p.accent, width: 1 };
    }
    box.text.style = { typeface: font, fontSize: isTitle ? 48 : 25, color: p.ink, bold: isTitle, insets: isTitle ? 0 : 24 };
  }
  return slide;
}
for (const [i,[label, category, fields]] of layoutSets.entries()) {
  const p = palettes[i % 3], pres = deck();
  const master = pres.masters.add(p.name + "母版");
  master.background.fill = p.paper;
  const layout = addLayout(pres, master, label, fields, p);
  layoutSample(pres,layout,label,fields,p);
  await save("layout-" + i, label, "Layout", "版式/" + category, "版式,占位符," + p.name, pres);
}
for (const [i, p] of palettes.entries()) {
  const pres = deck();
  const master = pres.masters.add(p.name + "母版");
  master.background.fill = p.paper;
  if (p.name === "夜蓝") master.setColorMap({
    bg1: "dk1", tx1: "lt1", bg2: "dk2", tx2: "lt2",
    accent1: "accent1", accent2: "accent2", accent3: "accent3", accent4: "accent4", accent5: "accent5", accent6: "accent6",
    hlink: "hlink", folHlink: "folHlink"
  });
  for (const [label, _, fields] of [layoutSets[0], layoutSets[1], layoutSets[2], layoutSets[7]]) {
    const layout = addLayout(pres, master, p.name + " · " + label, fields, p);
    layoutSample(pres, layout, p.name + " · " + label, fields, p);
  }
  const category = ["商务通用/咨询报告","企业品牌/品牌标准色","商务通用/年度汇报","商务通用/深色商务"][i];
  await save("master-" + i, p.name + "母版", "Master", "母版/" + category, p.name + ",母版,四种版式", pres);
}

await fs.writeFile(path.join(output, "decks.json"), JSON.stringify(index, null, 2) + "\n", "utf8");
console.log("Wrote " + index.length + " PowerPoint assets");
