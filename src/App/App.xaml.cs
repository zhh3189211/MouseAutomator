using System.IO;
using System.Windows;
using MouseAutomator.App.Services;
using MouseAutomator.Platform.Windows.Input;

namespace MouseAutomator.App;

public partial class App : Application
{
    public static ThemeService Theme { get; private set; } = null!;
    public static LocalizationService Loc { get; private set; } = null!;
    public static string ScriptsDirectory { get; private set; } = null!;

    /// <summary>配置读写（程序目录下的 config.json）。</summary>
    public static SettingsStore Settings { get; private set; } = null!;

    /// <summary>当前生效的配置对象。</summary>
    public static AppSettings Config { get; private set; } = null!;

    /// <summary>
    /// 取语言文本。单元测试或设计器里 Loc 尚未初始化时返回兜底值，
    /// 避免字段初始化器在构造前就触发空引用。
    /// </summary>
    public static string Text(string key, string fallback)
    {
        var loc = Loc;
        return loc is null ? fallback : loc[key];
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 单实例：已有实例在跑（可能正缩在托盘里）时，把它唤到前台，本次启动直接退出。
        if (!SingleInstance.TryAcquire())
        {
            SingleInstance.SignalRestore();
            Shutdown();
            return;
        }

        // Per-Monitor DPI 感知必须在创建任何窗口前设置。
        Dpi.EnablePerMonitorAwareness();

        // 先读配置再建界面：语言/皮肤必须是第一帧就正确，不能先画默认再改。
        Settings = new SettingsStore();
        Config = Settings.Load();

        Theme = new ThemeService();
        Theme.Apply(Theme.AvailableSkins.Any(s => s.Id == Config.Theme)
            ? Config.Theme
            : AppSettings.DefaultTheme);

        Loc = (LocalizationService)Current.Resources["Loc"];
        Loc.CurrentCulture = Loc.SupportedCultures.Contains(Config.Language)
            ? Config.Language
            : AppSettings.DefaultLanguage;

        // 首次运行落盘：让用户立刻能看到并手改 config.json。
        if (!File.Exists(Settings.Path))
        {
            Settings.Save(Config);
        }

        var appData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MouseAutomator");
        ScriptsDirectory = Path.Combine(appData, "scripts");
        Directory.CreateDirectory(ScriptsDirectory);

        MainWindow = new MainWindow();
        MainWindow.Show();

        // 自检开关：--shot <皮肤id> <输出路径> <页签>
        // 用 RenderTargetBitmap 直接在应用内渲染视觉树，避免外部 PrintWindow 抓到旧帧。
        // 仅 Debug 构建启用，正式版本不暴露该入口。
#if DEBUG
        if (e.Args.Length >= 4 && e.Args[0] == "--shot")
        {
            Theme.Apply(e.Args[1]);
            var target = e.Args[2];
            var tab = e.Args[3];
            var lang = e.Args.Length >= 5 ? e.Args[4] : null;
            var extra = e.Args.Length >= 6 && int.TryParse(e.Args[5], out var parsed) ? parsed : 0;
            var winWidth = e.Args.Length >= 7 && int.TryParse(e.Args[6], out var parsedWidth) ? parsedWidth : 0;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (MainWindow is MainWindow window)
                {
                    window.RunSelfCheckShot(target, tab, lang, extra, winWidth);
                }
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        // 托盘探针：--tray-probe <结果文件> <皮肤> [语言]
        // 「收进托盘 → 还原」全流程只有运行时能验，单测碰不到 NotifyIcon。
        if (e.Args.Length >= 3 && e.Args[0] == "--tray-probe")
        {
            var trayOut = e.Args[1];
            Theme.Apply(e.Args[2]);
            if (e.Args.Length >= 4 && Loc.SupportedCultures.Contains(e.Args[3]))
            {
                Loc.CurrentCulture = e.Args[3];
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (MainWindow is MainWindow window)
                {
                    window.RunTrayProbe(trayOut);
                }
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        // 关闭对话框自渲染：--dialog-shot <图片> <皮肤> [语言]
        // 对话框是独立窗口，PrintWindow 抓不到稳定帧；这里直接渲染它的内容树。
        if (e.Args.Length >= 3 && e.Args[0] == "--dialog-shot")
        {
            var dialogShot = e.Args[1];
            Theme.Apply(e.Args[2]);
            if (e.Args.Length >= 4 && Loc.SupportedCultures.Contains(e.Args[3]))
            {
                Loc.CurrentCulture = e.Args[3];
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (MainWindow is MainWindow window)
                {
                    var checkedState = e.Args.Length >= 5 && e.Args[4] == "checked";
                    window.RunDialogShot(dialogShot, checkedState);
                }
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        // 全局热键端到端探针：--hotkey-probe <结果文件> "<组合键，逗号分隔>"
        // 用 SendInput 真实按键，走一遍「低级钩子 → HotkeyManager → 命令」全链路，
        // 因为单元测试只能证明映射逻辑，证明不了钩子确实收到了键。
        if (e.Args.Length >= 3 && e.Args[0] == "--hotkey-probe")
        {
            var probeOut = e.Args[1];
            var combo = e.Args[2].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (MainWindow is MainWindow window)
                {
                    window.RunHotkeyProbe(probeOut, combo);
                }
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        // 坐标探针：--move-probe <x> <y> <结果文件>
        // 走真实的 WindowsInputSink.MoveTo，验证「采集坐标 → 注入落点」是否一致。
        if (e.Args.Length >= 4 && e.Args[0] == "--move-probe")
        {
            var targetX = int.Parse(e.Args[1]);
            var targetY = int.Parse(e.Args[2]);
            var reportPath = e.Args[3];

            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    var sink = new WindowsInputSink();
                    sink.MoveTo(new MouseAutomator.Core.Models.ScreenPoint(targetX, targetY));

                    var actual = Dpi.GetCursorPosition();
                    var screen = Dpi.GetVirtualScreen();
                    System.IO.File.WriteAllText(reportPath,
                        $"target={targetX},{targetY}\n" +
                        $"actual={actual.X},{actual.Y}\n" +
                        $"dx={actual.X - targetX}\n" +
                        $"dy={actual.Y - targetY}\n" +
                        $"virtualScreen={screen.X},{screen.Y},{screen.Width},{screen.Height}\n" +
                        $"flags=0x{WindowsInputSink.AbsoluteMoveFlags:X}\n");
                }
                catch (Exception ex)
                {
                    System.IO.File.WriteAllText(reportPath, $"error={ex.Message}\n");
                }

                Application.Current.Shutdown();
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        // 采集探针：--hook-probe <x> <y> <结果文件>
        // 把光标移到指定点，读「低级钩子报上来的坐标」，验证采集侧与真实光标一致。
        // 只移动、不点击，避免误触用户界面。
        if (e.Args.Length >= 4 && e.Args[0] == "--hook-probe")
        {
            var targetX = int.Parse(e.Args[1]);
            var targetY = int.Parse(e.Args[2]);
            var reportPath = e.Args[3];

            System.Threading.Tasks.Task.Run(() =>
            {
                var report = new System.Text.StringBuilder();
                MouseAutomator.Core.Models.ScreenPoint? hookPoint = null;

                // 注入的移动事件带 LLMHF_INJECTED 标志，默认过滤会看不到，这里关掉过滤。
                var source = new MouseAutomator.Platform.Windows.Input.WindowsEventSource
                {
                    FilterSelfInput = false,
                };
                source.InputOccurred += (_, raw) =>
                {
                    if (raw.Kind == MouseAutomator.Core.Models.RawEventKind.MouseMove)
                    {
                        hookPoint = raw.Position;
                    }
                };
                source.Start();

                try
                {
                    Thread.Sleep(400); // 等钩子线程装好
                    new WindowsInputSink().MoveTo(new MouseAutomator.Core.Models.ScreenPoint(targetX, targetY));
                    Thread.Sleep(400); // 等钩子回报

                    var actual = Dpi.GetCursorPosition();
                    report.AppendLine($"target={targetX},{targetY}");
                    report.AppendLine($"hook={hookPoint?.X},{hookPoint?.Y}");
                    report.AppendLine($"cursor={actual.X},{actual.Y}");
                    report.AppendLine(hookPoint is null
                        ? "captureError=钩子未收到移动事件"
                        : $"hookDx={hookPoint.Value.X - actual.X}\nhookDy={hookPoint.Value.Y - actual.Y}");
                }
                catch (Exception ex)
                {
                    report.AppendLine($"error={ex.Message}");
                }
                finally
                {
                    source.Dispose();
                    System.IO.File.WriteAllText(reportPath, report.ToString());
                    Dispatcher.Invoke(() => Application.Current.Shutdown());
                }
            });
        }
        // 配置探针：--dump-config <结果文件>
        // 输出「启动后真正生效」的语言/皮肤/窗口/热键，验证 config.json 确实被读进运行时。
        if (e.Args.Length >= 2 && e.Args[0] == "--dump-config")
        {
            var dumpPath = e.Args[1];

            Dispatcher.BeginInvoke(new Action(() =>
            {
                var report = new System.Text.StringBuilder();
                report.AppendLine($"language={Loc.CurrentCulture}");
                report.AppendLine($"theme={Theme.CurrentId}");

                if (MainWindow is Window window)
                {
                    report.AppendLine($"window={window.ActualWidth:F0}x{window.ActualHeight:F0}");
                }

                report.AppendLine($"configLanguage={Config.Language}");
                report.AppendLine($"configTheme={Config.Theme}");

                foreach (var action in Enum.GetValues<MouseAutomator.Platform.Windows.Hotkeys.HotkeyAction>())
                {
                    var binding = Config.ResolveHotkey(action);
                    report.AppendLine(
                        $"hotkey.{action}={MouseAutomator.Platform.Windows.Hotkeys.HotkeyCombo.Format(binding.Modifiers, binding.Key)}");
                }

                report.AppendLine($"configPath={Settings.Path}");
                report.AppendLine($"configError={Settings.LastError ?? "none"}");

                System.IO.File.WriteAllText(dumpPath, report.ToString());
                Current.Shutdown();
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
#endif
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // 及时释放单实例互斥量，避免异常退出后短时间「打不开程序」。
        SingleInstance.Release();
        base.OnExit(e);
    }
}
