using Microsoft.Win32;
using System.Diagnostics;
using System.Security;
using System.IO;

namespace BackgroundKiller;

public sealed class MainForm : Form
{
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    private readonly ListView processes = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
    private readonly ListView startup = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
    private readonly Label status = new() { Dock = DockStyle.Bottom, Height = 28, TextAlign = ContentAlignment.MiddleLeft };
    private readonly string backupKey = @"Software\360Utilities\BackgroundKiller\DisabledRun";
    private readonly string startupBackup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "360Utilities", "BackgroundKiller", "DisabledStartup");

    public MainForm()
    {
        Text = "Background Killer";
        Width = 1000; Height = 650;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);
        var processPage = new TabPage("Процессы");
        var startupPage = new TabPage("Автозапуск");
        processes.Columns.Add("Приложение", 300);
        processes.Columns.Add("PID", 90);
        processes.Columns.Add("Память", 130);
        processes.Columns.Add("Путь", 420);
        startup.Columns.Add("Название", 240);
        startup.Columns.Add("Источник", 150);
        startup.Columns.Add("Состояние", 120);
        startup.Columns.Add("Команда / файл", 420);
        var pbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(6) };
        var refreshP = new Button { Text = "Обновить", AutoSize = true };
        var end = new Button { Text = "Завершить выбранное приложение", AutoSize = true };
        refreshP.Click += (_, _) => LoadProcesses();
        end.Click += (_, _) => EndSelectedProcess();
        pbar.Controls.AddRange([refreshP, end]);
        processPage.Controls.Add(processes); processPage.Controls.Add(pbar);
        var sbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(6) };
        var refreshS = new Button { Text = "Обновить", AutoSize = true };
        var disable = new Button { Text = "Отключить автозапуск", AutoSize = true };
        var enable = new Button { Text = "Включить обратно", AutoSize = true };
        refreshS.Click += (_, _) => LoadStartup();
        disable.Click += (_, _) => DisableSelectedStartup();
        enable.Click += (_, _) => EnableSelectedStartup();
        sbar.Controls.AddRange([refreshS, disable, enable]);
        startupPage.Controls.Add(startup); startupPage.Controls.Add(sbar);
        tabs.TabPages.Add(processPage); tabs.TabPages.Add(startupPage);
        Controls.Add(tabs); Controls.Add(status);
        LoadProcesses(); LoadStartup();
    }

    private void LoadProcesses()
    {
        processes.BeginUpdate(); processes.Items.Clear();
        foreach (var p in Process.GetProcesses().OrderBy(x => SafeName(x)))
        {
            try
            {
                var item = new ListViewItem(SafeName(p)) { Tag = p.Id };
                item.SubItems.Add(p.Id.ToString());
                item.SubItems.Add($"{p.WorkingSet64 / 1024d / 1024d:N1} MB");
                string path; try { path = p.MainModule?.FileName ?? ""; } catch { path = "Недоступно"; }
                item.SubItems.Add(path); processes.Items.Add(item);
            }
            catch { }
            finally { p.Dispose(); }
        }
        processes.EndUpdate();
        status.Text = $"Процессов: {processes.Items.Count}. Системные процессы защищены ограничениями Windows.";
    }

    private static string SafeName(Process p) { try { return p.ProcessName; } catch { return "(недоступно)"; } }

    private void EndSelectedProcess()
    {
        if (processes.SelectedItems.Count == 0) { status.Text = "Сначала выберите процесс."; return; }
        var item = processes.SelectedItems[0];
        int pid = (int)item.Tag!;
        string name = item.Text;
        if (MessageBox.Show($"Завершить приложение «{name}» (PID {pid})? Несохранённые данные могут потеряться.", "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        try { using var p = Process.GetProcessById(pid); p.Kill(); p.WaitForExit(2500); status.Text = $"Запрос на завершение отправлен: {name}."; }
        catch (Exception ex) { status.Text = $"Не удалось завершить процесс: {ex.Message}"; }
        LoadProcesses();
    }

    private void LoadStartup()
    {
        startup.BeginUpdate(); startup.Items.Clear();
        ReadRunKey(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "HKCU Run", true);
        ReadRunKey(Registry.CurrentUser, backupKey, "Резерв HKCU", false);
        AddStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), false);
        AddStartupFolder(startupBackup, true);
        startup.EndUpdate();
        status.Text = "Управление автозапуском текущего пользователя. Системные службы и защитные компоненты не изменяются.";
    }

    private void ReadRunKey(RegistryKey root, string subkey, string source, bool enabled)
    {
        try
        {
            using var key = root.OpenSubKey(subkey, false);
            if (key == null) return;
            foreach (var name in key.GetValueNames())
            {
                string command = Convert.ToString(key.GetValue(name)) ?? "";
                var row = new ListViewItem(name) { Tag = new StartupEntry("registry", name, command, enabled, subkey) };
                row.SubItems.Add(source); row.SubItems.Add(enabled ? "Включён" : "Отключён"); row.SubItems.Add(command); startup.Items.Add(row);
            }
        }
        catch (SecurityException) { }
    }

    private void AddStartupFolder(string folder, bool disabled)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.GetFiles(folder))
            {
                var row = new ListViewItem(Path.GetFileName(file)) { Tag = new StartupEntry("file", Path.GetFileName(file), file, !disabled, folder) };
                row.SubItems.Add(disabled ? "Резерв папки" : "Папка автозапуска");
                row.SubItems.Add(disabled ? "Отключён" : "Включён"); row.SubItems.Add(file); startup.Items.Add(row);
            }
        }
        catch { }
    }

    private void DisableSelectedStartup()
    {
        if (startup.SelectedItems.Count == 0) { status.Text = "Выберите запись автозапуска."; return; }
        if (startup.SelectedItems[0].Tag is not StartupEntry e || !e.Enabled) { status.Text = "Эта запись уже отключена."; return; }
        if (MessageBox.Show($"Отключить автозапуск «{e.Name}»? Программа не удаляется.", "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            if (e.Kind == "registry")
            {
                using var source = Registry.CurrentUser.OpenSubKey(e.Location, true) ?? throw new InvalidOperationException("Не удалось открыть раздел автозапуска.");
                using var backup = Registry.CurrentUser.CreateSubKey(backupKey) ?? throw new InvalidOperationException("Не удалось создать резервный раздел.");
                backup.SetValue(e.Name, e.Command); source.DeleteValue(e.Name, false);
            }
            else
            {
                Directory.CreateDirectory(startupBackup);
                string target = Path.Combine(startupBackup, e.Name);
                if (File.Exists(target)) target = Path.Combine(startupBackup, Guid.NewGuid().ToString("N") + "_" + e.Name);
                File.Move(e.Command, target);
            }
            LoadStartup(); status.Text = $"Автозапуск отключён: {e.Name}.";
        }
        catch (Exception ex) { status.Text = $"Ошибка: {ex.Message}"; }
    }

    private void EnableSelectedStartup()
    {
        if (startup.SelectedItems.Count == 0) { status.Text = "Выберите отключённую запись."; return; }
        if (startup.SelectedItems[0].Tag is not StartupEntry e || e.Enabled) { status.Text = "Выбранная запись уже включена."; return; }
        try
        {
            if (e.Kind == "registry")
            {
                using var backup = Registry.CurrentUser.OpenSubKey(backupKey, true) ?? throw new InvalidOperationException("Резервная запись не найдена.");
                using var target = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run") ?? throw new InvalidOperationException("Не удалось открыть автозапуск.");
                target.SetValue(e.Name, backup.GetValue(e.Name) ?? e.Command); backup.DeleteValue(e.Name, false);
            }
            else
            {
                string destination = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), e.Name);
                if (File.Exists(destination)) throw new IOException("Файл с таким именем уже есть в папке автозапуска.");
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!); File.Move(e.Command, destination);
            }
            LoadStartup(); status.Text = $"Автозапуск восстановлен: {e.Name}.";
        }
        catch (Exception ex) { status.Text = $"Ошибка восстановления: {ex.Message}"; }
    }

    private sealed record StartupEntry(string Kind, string Name, string Command, bool Enabled, string Location);
}
