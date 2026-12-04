# 定时静音 / 熄屏助手

一个 Windows 桌面小工具：到点自动**静音**、到点自动**恢复声音**，顺带支持到点**熄屏**、到点**亮屏**。

现在是原生 C# WPF 程序（.NET Framework 4.8，Win10/11 自带），主程序约 100KB，**不需要安装 Python、不需要装运行库、不需要联网**。

```
dist/
├── SoundScreenScheduler.exe              绿色版主程序（双击即用）
└── SoundScreenScheduler-Setup-1.0.0.exe  安装程序（推荐）
```

---

## 一、安装（推荐）

双击 `SoundScreenScheduler-Setup-1.0.0.exe`：

1. 默认装到 `%LOCALAPPDATA%\Programs\SoundScreenScheduler`，**不要管理员权限**，可以「浏览…」换位置。
2. 勾选「同时在桌面创建快捷方式」按需选择。
3. 点「安装」→ 完成后可以「立即启动」。

装完会有：

- 开始菜单项「定时静音 · 熄屏助手」
- 「设置 → 应用」里的卸载条目（或到安装目录双击 `uninstall.exe`）
- 安装目录里的 `uninstall.exe`

> 首次运行安装程序或主程序，Windows 可能弹「已保护你的电脑 → 更多信息 → 仍要运行」——因为程序没有代码签名，源码全在本目录可自查。

不想装也可以：直接双击 `dist/SoundScreenScheduler.exe` 用绿色版，功能完全一样。

## 二、怎么用

1. 在窗口里设置：
   - **静音时间 / 恢复时间**（打开「声音」开关）
   - **熄屏时间 / 亮屏时间**（打开「屏幕」开关）
   - **生效日**：每天 / 工作日 / 周末
   - **启动时按当前时段校正**：比如你 00:30 才开电脑，而设定的是 23:00 静音、07:00 恢复，勾选后打开即静音，不会出现「已经过了静音点却没静音」。
2. 点 **保存并应用**。顶部状态卡会实时显示「距『静音』还有几小时几分」。
3. 关窗口不会退出程序，它会缩到**任务栏右下角托盘**继续守时；托盘图标在静音时会变成带红色斜杠的深色版本，鼠标悬浮能看到下一次事件。右键托盘图标 →「退出」才是真退出。
4. 勾选「开机自动启动」后，登录后程序会在后台静默启动（不弹窗口），双击托盘图标打开设置。

### 命令行

| 命令 | 作用 |
| --- | --- |
| `SoundScreenScheduler.exe` | 打开设置窗口（已在后台运行则把它唤到前台） |
| `SoundScreenScheduler.exe --minimized` | 启动但不弹窗口，只在托盘守时 |
| `SoundScreenScheduler.exe --exit` | 让后台实例优雅退出 |
| `SoundScreenScheduler-Setup-1.0.0.exe --quiet` | 不弹界面直接安装到默认位置 |
| `... --quiet --uninstall [--purge] [--target "目录"]` | 静默卸载（`--purge` 连配置一起删） |

## 三、时间怎么填

- 直接键入 `HH:mm`（24 小时制），也可以点输入框右侧的 ▲▼ 逐分钟调整，或选中后用键盘上下键。
- **静音时间晚于恢复时间 = 跨夜**：`23:00` 静音 → 次日 `07:00` 恢复，这是最常用的写法。
- 同一天内的短时段也支持：`12:00` 静音 → `13:30` 恢复。
- 两个时间填成一样，视为该计划不生效（避免全天静音这种事故）。

## 四、功能说明

| 功能 | 实现方式 | 说明 |
| --- | --- | --- |
| 静音 / 恢复 | Windows Core Audio API（WASAPI `IAudioEndpointVolume`） | 控制**系统默认播放设备**的静音开关，蓝牙耳机切换后仍然生效（每次都重新取当前默认设备） |
| 熄屏 | 向系统广播 `WM_SYSCOMMAND / SC_MONITORPOWER` | 只关显示器，程序照常运行、照常守时 |
| 亮屏 | `SC_MONITORPOWER -1` + 微小鼠标事件 | 部分机型只发广播唤不醒，补一个 1 像素的鼠标位移触发唤醒 |
| 开机自启 | 写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | 指向安装后的 exe 并带 `--minimized`；取消勾选并保存即删除该项 |
| 托盘 | `NotifyIcon` | 图标随静音状态切换，菜单含显示/切换静音/熄屏/退出 |
| 单实例 | 命名互斥体 + 事件 | 重复启动只唤出已有窗口，不会开出第二份 |

## 五、文件与目录

| 位置 | 作用 |
| --- | --- |
| `src/App/` | 主程序（WPF 界面 + 定时逻辑 + 音频/屏幕控制） |
| `src/Setup/` | 安装/卸载程序 |
| `tools/make-icon.ps1` | 生成 `res/` 里的图标（ICO 多尺寸 + 托盘 PNG） |
| `tests/` | 逻辑自检（配置读写、时间窗、生效日、下一次事件推算） |
| `build.ps1` | 一键构建，产物落到 `dist/` |
| `%APPDATA%\SoundScreenScheduler\config.json` | 配置（可手改，字段与旧版一致） |
| `%APPDATA%\SoundScreenScheduler\app.log` | 运行日志，排查问题看这里 |

构建：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1        # 出 dist/ 两个 exe
powershell -ExecutionPolicy Bypass -File tests/run.ps1    # 跑逻辑自检
```

## 六、常见问题

**1. 到点了没静音？**
先看 `%APPDATA%\SoundScreenScheduler\app.log` 有没有对应时间的 `触发 Mute` 记录。
- 没有记录：多半是生效日不匹配（比如选了「工作日」而今天是周六）。
- 有记录但仍未静音：说明当前默认播放设备被其它程序独占或切换了设备，在「音量合成器」里确认默认设备后再试。

**2. 熄屏后马上又亮了？**
这是系统的正常行为：任何鼠标/键盘/触摸板活动都会唤醒显示器。定时熄屏只是「到点帮你按一下电源键关屏」，不是锁屏。想让屏幕保持关闭，把鼠标放稳、别碰触控板。

**3. 远程桌面 / 虚拟机会不生效？**
`SC_MONITORPOWER` 依赖显示器驱动响应；远程桌面会话里通常无效（那边显示的是会话画面，不是物理输出）。静音功能不受影响。

**4. 杀毒软件报警？**
程序会写注册表自启项、创建快捷方式，某些安全软件会提示。源码全部明文可自查，也可以只用绿色版（不写注册表就勾选掉自启）。

**5. 想改成别的行为（比如锁屏而不是熄屏）？**
在 `src/App/Native/MonitorPower.cs` 里加一个方法（锁屏可用 `user32.dll` 的 `LockWorkStation`），再在 `Services/Scheduler.cs` 的计划表里换成新动作即可。

**6. 旧版 PowerShell 脚本还在吗？**
`SoundScreenScheduler.ps1`、`启动.bat`、`退出.bat` 暂时保留在目录里做对照。新版确认没问题后可以删除；旧版如果生成过 `config.json`，新版首次运行会自动迁移到 `%APPDATA%`。

**7. 卸载后配置还在吗？**
在。卸载默认保留 `%APPDATA%\SoundScreenScheduler`（重装会自动读取），要一起清掉就在卸载界面勾选「同时删除配置与日志」，或用 `uninstall.exe --quiet --uninstall --purge`。
