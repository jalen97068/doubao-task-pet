<div align="center">
  <img src="docs/assets/banner.png" alt="豆包任务桌宠 — 头顶的问号，是还在跑的对话" width="100%">
</div>

<h1 align="center">豆包任务桌宠</h1>

<p align="center">
  <b>头顶的问号，是还在跑的对话。</b><br>
  跑完、你还没打开看 → 变成绿色对勾，一直保留。
</p>

<p align="center">
  <a href="https://github.com/jalen97068/doubao-task-pet/releases/latest"><img src="https://img.shields.io/github/v/release/jalen97068/doubao-task-pet?style=for-the-badge&color=7C5CFF&label=release" alt="Release"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-0F172A?style=for-the-badge&logo=windows&logoColor=white" alt="Windows">
  <img src="https://img.shields.io/badge/runtime-.NET%20Framework%204.8-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET">
  <img src="https://img.shields.io/badge/license-MIT-33C46A?style=for-the-badge" alt="MIT">
</p>

<p align="center">
  <a href="https://github.com/jalen97068/doubao-task-pet/releases/latest"><img src="https://img.shields.io/badge/Download-Windows%20%E7%89%88-33C46A?style=for-the-badge&logo=windows&logoColor=white" alt="Download"></a>
  <a href="https://github.com/jalen97068/doubao-task-pet"><img src="https://img.shields.io/badge/Source-GitHub-181717?style=for-the-badge&logo=github&logoColor=white" alt="Source"></a>
  <a href="https://jalen97068.github.io/doubao-task-pet/"><img src="https://img.shields.io/badge/Live%20Demo-%E5%9C%A8%E7%BA%BF%E9%A2%84%E8%A7%88-7C5CFF?style=for-the-badge&logo=googlechrome&logoColor=white" alt="Live Demo"></a>
  <a href="https://github.com/jalen97068/doubao-task-pet/stargazers"><img src="https://img.shields.io/github/stars/jalen97068/doubao-task-pet?style=for-the-badge&color=F6E3B4" alt="Stars"></a>
</p>

> 一个零依赖的 Windows 桌面宠物。  
> 它不陪你打字，只安静地告诉你：**豆包还有几个对话在跑、哪几个跑完了你还没看。**

---

## 它解决什么

豆包办公 / 任务模式的对话经常要跑很久。你切去浏览器、微信、终端，回来时已经分不清：

- 刚才那个对话到底跑完没有？
- 跑完了，但我还没打开看，会不会漏掉？
- 我同时开了三个任务，现在还剩几个？

桌宠把这些问题压缩成头顶的几个标记：

| 头顶标记 | 含义 |
| --- | --- |
| `?` | 这个对话还在跑 |
| 绿色 `✓` | 这个对话跑完了，你还没打开看 |
| 什么都没有 | 当前没有在跑的对话，也没有未读 |

`✓` 会一直保留。只有你**打开那个对话**，或者**点一下它**，才会消失。

---

## 它长什么样

<div align="center">
  <img src="preview.png" alt="运行中 / 完成未读 两种状态" width="86%">
</div>

手绘水彩风格，运行态是奶油黄，全部完成是鼠尾草绿。每 4–7 秒眨一次眼，每 6 秒呼吸一次，其他时间完全静止、不抢焦点、不晃不弹。

---

## 功能

- **一眼状态**：每个 `?` 对应一个正在跑的对话，完成变绿色 `✓` 并保留。
- **未读不丢**：`✓` 存在 `unread.txt`，重编译、重启、关机再开都还在。
- **打开即消勾**：切到哪个已完成的对话，只收掉那一个 `✓`，不用手点；也可右键关掉。
- **始终置顶不失效**：每 2 秒核对一次窗口置顶状态，被别的程序挤下去会自动抢回来；被大窗口盖住一半以上会重新浮到最前。
- **零依赖**：单文件 exe，Win10 1803+ / Win11 自带 .NET Framework 4.8，不装 Python、不装运行库。
- **不打扰**：透明背景、点穿、低频眨眼呼吸、可选置顶。
- **桌面级小工具**：滚轮缩放、托盘常驻、关闭只隐藏、开机自启。
- **本地优先**：只读豆包本地会话记录，不上传任何内容；对外只有 `127.0.0.1:8765` 本机接口。

---

## 快速开始

1. 打开 [Releases](https://github.com/jalen97068/doubao-task-pet/releases/latest)，下载 `DoubaoTaskPet-v1.0.9.zip`。
2. 解压，双击 `DoubaoPet.exe`。
3. 第一次运行会出现在主屏右下角；拖动摆到你喜欢的位置。

> Windows 可能弹 SmartScreen「未知发布者」：点「更多信息 → 仍要运行」。这是未签名的开源 exe 的正常提示。

右键菜单里可以：调整大小、始终置顶、跟随豆包对话、打开对话自动消勾、开机自动启动、退出。

---

## 它怎么知道对话跑完了

豆包桌面版会在本地写两类状态：

- `trajectory.jsonl`：每个任务型对话的会话轨迹，用来判断「这一轮还在不在跑」。
- `saman_frontend_*.log`：前端事件流，`on_message_session_end` 是「这一轮真正结束」的信号。

桌宠只读这两处：

1. 会话轨迹决定什么时候亮 `?`；
2. 结束事件决定什么时候从 `?` 变 `✓`；
3. **普通问答、跑在云电脑上的任务**本地没有会动的会话轨迹，直接由 `on_message_session_start` / `on_message_session_end` 驱动 `?` → `✓`，所以主窗口聊天也有反应；
   - 云电脑任务（`computer_type:"cloud"`）与前端重连的任务流（`chat_session_scene:"resume_task"`）**一律以事件为准**：哪怕这个对话早年在本地跑过、留着一个旧目录（目录永远不会再更新），start 也照收，不会把它的问号丢掉；
   - 重启桌宠时，启动第一次巡检会扫一遍当日最新日志：某个对话最后一次事件是云任务的 start、之后没有 end，就把 `?` 补回来（日志 `EVT_START_BOOT`，4 小时以前的 start 不补）；
   - 按回车时键盘钩子先亮一个占位 `?`（`__doubao_send__`），等真实会话认领。若这条消息是**排进一个正在跑的对话**（日志 `input_submit_route` 指向的对话本来就在跑，不会再有新的 start 事件），占位 `?` 是多余的，立刻撤掉（日志 `SEND_DUP`），不会在任务结束后留一个没人接的 `?`；
4. 只有轨迹里**追加了新的用户消息**，才把 `✓` 翻回 `?`。定时任务跑完后的工具结果、报告落盘只是补写，不算新一轮——桌宠会记下每个对话判完成时的文件长度（`donebase.txt`），只认比它更新的用户消息。
5. 长任务跑完一条正式回复后常会自己继续调工具（几十步）。如果追加内容里出现**新的助手工具调用**，说明这一轮还在跑，会立刻重新点亮 `?`；只追加 `role:"tool"` 的结果则视为收尾补写，状态不动。
6. 判完成前先等文件安静 6 秒，避免「中间那条像正式回复的消息」让绿勾闪一下又变回问号。
7. 多智能体对话（主 Agent 把活交给 Organizer / 子 Agent）里，主 Agent 说完「已交给子 Agent…」就会先发一条结束事件，这时子 Agent 其实还在后台跑。桌宠收到结束事件会先看：会话目录 `agents\` 下有没有 `o_`（Organizer）/ `s_`（子 Agent）目录，且任务公告板 `board.md` 还有「进行中」的任务（最近 3 分钟刷新过）或前端日志最近 2 分钟还有子 Agent 的动静。有就先把 `?` 挂着（日志 `EVT_END_HOLD`），等子 Agent 真正收工再翻 `✓`（`EVT_SUB_DONE`）；单智能体对话不受影响。

这样不会出现旧版那种「豆包还在想，问号先没了」或者「最后写的是工具结果，永远不变绿」的问题。

> 所有路径都在 `%LOCALAPPDATA%\Doubao\User Data` 下，只读，不修改豆包文件。

---

## 打开对话自动消勾

豆包窗口标题就是当前打开的对话名（例如「02抽取数据 - 豆包」）。桌宠每 0.6 秒读一次前台窗口标题，再和日志里的「对话 ID ↔ 标题」映射比对：

- 只有**唯一匹配**到一个已完成对话时才收 `✓`；
- 同名、改名旧名有歧义，或标题是「新对话」这类通用名时，不会误收；
- 只收当前打开的那一个，不会切换一下就把所有 `✓` 清空；
- 标题对不上的对话（普通问答、默认名对话）走兜底：豆包打开对话时会写一条 `load_conversation_info`（`initChatView`），桌宠收到就收掉那一个 `✓`。

自动消勾默认开启，可在右键菜单关闭；关闭后仍然可以手点 `✓`。

---

## 「始终置顶」为什么能一直有效

Windows 里的置顶不是一条永久属性，而是一次**插队请求**：谁后来把自己插到置顶队列最前面，谁就在上面。所以一个置顶窗口用久了，常见三种「掉下去」：

1. 别的程序（某些播放器、悬浮窗、远程桌面、全屏切换）把自己插到最前，甚至把我们的置顶标志清掉；
2. 系统经历锁屏、分辨率变化、DWM 重排之后，窗口不再位于置顶队列；
3. **置顶标志还在、但其实已经被排到普通窗口后面**——点任务栏把之前最小化的窗口叫回前台时最常出现。这时光看标志是看不出来的，任何普通窗口都能盖住它。

桌宠的核对方式：

- 置顶标志丢了 → 立刻补回来（`events.log` 里记 `TOPMOST_FIX`）；
- 标志还在、但头顶已经出现普通窗口 → 说明掉出了置顶队列，直接重新插回队首（`TOPMOST_BAND`）；
- 还置顶、但被别的置顶窗口盖住超过一半 → 重新插回队首（`TOPMOST_RAISE`），20 秒内最多抢一次，避免和别的程序来回抢。

除了每 2 秒一次的核对，还挂了前台窗口变化的监听：你从任务栏切回某个窗口的瞬间就重新核对一次（`TOPMOST_FG`），实测 0.1 秒内补回，不用等下一次轮询。

小面积的遮挡（比如输入法状态栏压在角落）不处理；真正的全屏应用（铺满显示器且没有标题栏）也让路，不跟它抢。

---

## 从源码构建

```bash
git clone https://github.com/jalen97068/doubao-task-pet.git
cd doubao-task-pet
```

双击 `build.cmd`。它用 Windows 自带的 `csc.exe`，不需要 Visual Studio、.NET SDK、Python。

仓库里已经带了编译所需的两态形象和图标，克隆下来直接构建即可。

---

## 兼容与限制

- **系统**：Windows 10 1803+ / Windows 11。
- **豆包**：豆包桌面版。办公 / 任务型对话靠会话轨迹判断，普通问答与云电脑任务靠会话事件判断（v1.0.1 起）。
- **标题重名**：打开对话自动消勾会跳过有歧义的标题，手点 `✓` 仍然有效。
- **未签名 exe**：SmartScreen 会提示，选择「仍要运行」即可。

---

## 目录结构

```text
.
├── src/DoubaoPet.cs          # 单文件 C# 源码，GDI+ 分层窗口
├── assets/pet/               # 两态形象（编译时嵌入 exe）
├── assets/DoubaoPet.ico      # 应用图标
├── build.cmd                 # 双击构建
├── pet-status.ps1            # 命令行发状态
├── docs/                     # GitHub Pages 落地页
└── .github/workflows/        # 自动构建 Release / 部署 Pages
```

---

## 隐私

- 不联网、不上传、不埋点。
- 不读取聊天正文，只读会话轨迹的「角色/时间/文件长度」和事件名。
- `config.json`、`unread.txt`、`titles.txt`、`events.log`、`seen_end.txt`、`donebase.txt` 都是本机运行期文件，已在 `.gitignore` 里排除。

---

## License

[MIT](LICENSE) © 2026 Jalen

<div align="center">
  <sub>如果它帮你少看了几次「跑完没有」，点个 ⭐ 就是最好的支持。</sub>
</div>
