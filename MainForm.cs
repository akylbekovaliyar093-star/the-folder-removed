using System.Diagnostics;
using System.Security.Principal;

namespace FolderRemover;

public sealed class MainForm : Form
{
    private readonly ListBox _results = new();
    private readonly Button _scanButton = new();
    private readonly Button _deleteButton = new();
    private readonly Label _status = new();
    private readonly TextBox _selectedPath = new();

    public MainForm()
    {
        Text = "360 Folder Remover";
        MinimumSize = new Size(760, 500);
        Size = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(25, 27, 32);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        var title = new Label
        {
            Text = "360 Folder Remover",
            Font = new Font("Segoe UI", 20, FontStyle.Bold),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(24, 20)
        };
        Controls.Add(title);

        var subtitle = new Label
        {
            Text = "Поиск всех папок, в названии которых есть «360», в C:\\Program Files",
            ForeColor = Color.Gainsboro,
            AutoSize = true,
            Location = new Point(27, 64)
        };
        Controls.Add(subtitle);

        _scanButton.Text = "Найти папки";
        _scanButton.SetBounds(24, 105, 150, 38);
        StyleButton(_scanButton, Color.FromArgb(45, 105, 190));
        _scanButton.Click += async (_, _) => await ScanAsync();
        Controls.Add(_scanButton);

        _results.SetBounds(24, 160, 830, 235);
        _results.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _results.BackColor = Color.FromArgb(37, 40, 47);
        _results.ForeColor = Color.White;
        _results.BorderStyle = BorderStyle.FixedSingle;
        _results.SelectedIndexChanged += (_, _) =>
        {
            _selectedPath.Text = _results.SelectedItem?.ToString() ?? "";
            _deleteButton.Enabled = _results.SelectedIndex >= 0;
        };
        Controls.Add(_results);

        var pathLabel = new Label
        {
            Text = "Выбранный путь:",
            AutoSize = true,
            Location = new Point(24, 410),
            ForeColor = Color.Gainsboro,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left
        };
        Controls.Add(pathLabel);

        _selectedPath.SetBounds(24, 435, 830, 28);
        _selectedPath.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _selectedPath.ReadOnly = true;
        _selectedPath.BackColor = Color.FromArgb(37, 40, 47);
        _selectedPath.ForeColor = Color.White;
        _selectedPath.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_selectedPath);

        _deleteButton.Text = "Удалить выбранную папку";
        _deleteButton.SetBounds(24, 480, 245, 40);
        _deleteButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        _deleteButton.Enabled = false;
        StyleButton(_deleteButton, Color.FromArgb(170, 55, 55));
        _deleteButton.Click += async (_, _) => await DeleteSelectedAsync();
        Controls.Add(_deleteButton);

        _status.Text = "Готово к поиску.";
        _status.AutoSize = true;
        _status.Location = new Point(290, 490);
        _status.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        _status.ForeColor = Color.LightGray;
        Controls.Add(_status);

        if (!IsAdministrator())
            _status.Text = "Запрос прав администратора не подтверждён.";
    }

    private static void StyleButton(Button button, Color color)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = color;
        button.ForeColor = Color.White;
        button.Cursor = Cursors.Hand;
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private async Task ScanAsync()
    {
        _scanButton.Enabled = false;
        _deleteButton.Enabled = false;
        _results.Items.Clear();
        _selectedPath.Clear();
        _status.Text = "Идёт поиск в C:\\Program Files...";

        try
        {
            var found = await Task.Run(FindFolders);
            foreach (var path in found)
                _results.Items.Add(path);

            _status.Text = $"Найдено папок: {found.Count}";
            if (found.Count == 0)
                MessageBox.Show(this, "Папки, в названии которых есть «360», не найдены.", "Поиск завершён",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            _status.Text = "Ошибка поиска.";
            MessageBox.Show(this, ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _scanButton.Enabled = true;
        }
    }

    private static List<string> FindFolders()
    {
        var found = new List<string>();
        var pending = new Stack<string>();
        const string searchRoot = @"C:\Program Files";
        if (!Directory.Exists(searchRoot))
            return found;
        pending.Push(searchRoot);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            IEnumerable<string> children;

            try { children = Directory.EnumerateDirectories(current).ToArray(); }
            catch (UnauthorizedAccessException) { continue; }
            catch (IOException) { continue; }

            foreach (var child in children)
            {
                try
                {
                    var attributes = File.GetAttributes(child);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        continue;

                    if (Path.GetFileName(child).Contains("360", StringComparison.OrdinalIgnoreCase))
                        found.Add(child);

                    // Продолжаем обход, чтобы находить совпадения и во вложенных папках.
                    pending.Push(child);
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }
        }

        found.Sort(StringComparer.OrdinalIgnoreCase);
        return found;
    }

    private async Task DeleteSelectedAsync()
    {
        if (_results.SelectedItem is not string path)
            return;

        if (!IsSafeTarget(path))
        {
            MessageBox.Show(this, "Этот путь защищён от удаления.", "Операция запрещена",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var answer = MessageBox.Show(this,
            $"Будет удалена выбранная папка и её содержимое:\n\n{path}\n\nПродолжить?",
            "Подтверждение удаления", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (answer != DialogResult.Yes)
            return;

        _deleteButton.Enabled = false;
        _status.Text = "Удаление...";

        try
        {
            await Task.Run(() => Directory.Delete(path, recursive: true));
            var deletedPrefix = path.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            for (var i = _results.Items.Count - 1; i >= 0; i--)
            {
                var itemPath = _results.Items[i]?.ToString();
                if (itemPath is not null &&
                    (string.Equals(itemPath, path, StringComparison.OrdinalIgnoreCase) ||
                     itemPath.StartsWith(deletedPrefix, StringComparison.OrdinalIgnoreCase)))
                    _results.Items.RemoveAt(i);
            }
            _selectedPath.Clear();
            _status.Text = "Папка удалена.";
            MessageBox.Show(this, "Выбранная папка удалена.", "Готово",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status.Text = "Не удалось удалить папку.";
            MessageBox.Show(this,
                "Windows не разрешила удалить папку. Возможно, файлы используются другой программой или нет доступа.\n\n" +
                "Закройте программу, которая использует эту папку, и попробуйте снова.\n\n" + ex.Message,
                "Удаление не выполнено", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _deleteButton.Enabled = _results.SelectedIndex >= 0;
        }
    }

    private static bool IsSafeTarget(string path)
    {
        try
        {
            var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
            if (!Path.GetFileName(full).Contains("360", StringComparison.OrdinalIgnoreCase))
                return false;

            var allowedRoot = Path.GetFullPath(@"C:\Program Files").TrimEnd(Path.DirectorySeparatorChar);
            if (!full.StartsWith(allowedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return false;

            var root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root) || string.Equals(full, root.TrimEnd(Path.DirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase))
                return false;

            var windows = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows))
                .TrimEnd(Path.DirectorySeparatorChar);
            if (full.StartsWith(windows + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(full, windows, StringComparison.OrdinalIgnoreCase))
                return false;

            return string.Equals(Path.GetPathRoot(full), @"C:\", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
