using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using MouseAutomator.Core.Models;
using MouseAutomator.Core.Storage;

namespace MouseAutomator.App.ViewModels;

/// <summary>脚本库：保存/加载/导入导出，按标签筛选。串行批量执行走主视图模型。</summary>
public sealed class ScriptLibraryViewModel : ViewModelBase
{
    private readonly ScriptStore _store = new();
    private readonly Action<Script> _onLoad;
    private readonly Func<Script> _getCurrent;
    private string _filterTag = string.Empty;

    public ObservableCollection<string> ScriptFiles { get; } = [];
    public string FilterTag
    {
        get => _filterTag;
        set { SetProperty(ref _filterTag, value); Refresh(); }
    }

    public RelayCommand RefreshCommand { get; }
    public RelayCommand LoadCommand { get; }
    public RelayCommand ExportCommand { get; }
    public RelayCommand ImportCommand { get; }

    public ScriptLibraryViewModel(Action<Script> onLoad, Func<Script> getCurrent)
    {
        _onLoad = onLoad;
        _getCurrent = getCurrent;
        RefreshCommand = new RelayCommand(Refresh);
        LoadCommand = new RelayCommand(p => Load(p as string));
        ExportCommand = new RelayCommand(Export);
        ImportCommand = new RelayCommand(Import);
        Refresh();
    }

    private string? _selectedName;

    public void LoadScriptByName(string name)
    {
        _selectedName = name;
        Load(name);
    }

    public void DeleteSelected()
    {
        if (_selectedName is null)
        {
            return;
        }

        try
        {
            File.Delete(Path.Combine(App.ScriptsDirectory, _selectedName + ".json"));
            _selectedName = null;
            Refresh();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message);
        }
    }

    public void Refresh()
    {
        ScriptFiles.Clear();
        if (!Directory.Exists(App.ScriptsDirectory))
        {
            return;
        }

        foreach (var file in Directory.GetFiles(App.ScriptsDirectory, "*.json")
                     .OrderBy(f => File.GetLastWriteTimeUtc(f)))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (!string.IsNullOrWhiteSpace(FilterTag) &&
                !name.Contains(FilterTag, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            ScriptFiles.Add(name);
        }
    }

    public string Save(Script script)
    {
        var name = string.IsNullOrWhiteSpace(script.Name) ? $"script-{DateTime.Now:yyyyMMdd-HHmmss}" : script.Name;
        var safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
        var path = Path.Combine(App.ScriptsDirectory, safe + ".json");
        _store.Save(script, path);
        Refresh();
        return path;
    }

    private void Load(string? name)
    {
        if (name is null)
        {
            return;
        }

        try
        {
            var script = _store.Load(Path.Combine(App.ScriptsDirectory, name + ".json"));
            _onLoad(script);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, App.Loc.Get("error.invalid"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Export()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "JSON (*.json)|*.json",
            FileName = "script.json",
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            _store.Save(_getCurrent(), dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, App.Loc.Get("error.invalid"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Import()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON (*.json)|*.json" };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var script = _store.Load(dialog.FileName);
            Save(script);
            _onLoad(script);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, App.Loc.Get("error.invalid"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
