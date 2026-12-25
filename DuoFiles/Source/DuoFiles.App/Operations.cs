using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using DuoFiles.Core;

namespace DuoFiles.App;

public sealed partial class MainView
{
    private void Keys(object? sender, KeyEventArgs e)
    {
        if (busy || IsModal) return;
        e.Handled = true;
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        Action? action = e.Key switch
        {
            Key.Tab => () => { Active(1 - State.Active); lists[State.Active].Focus(); }
            ,
            Key.Enter or Key.F3 or Key.F4 => Open,
            Key.Back => () => { Current.Up(); Refresh(); }
            ,
            Key.F1 => Help,
            Key.F2 => Rename,
            Key.F5 => () => Transfer(false),
            Key.F6 => () => Transfer(true),
            Key.F7 => () => Create(true),
            Key.F8 or Key.Delete => Delete,
            Key.Space => MeasureSelected,
            Key.L when ctrl => PathDialog,
            Key.F when ctrl => Filter,
            Key.D when ctrl => ToggleStar,
            Key.N when ctrl => () => Create(false),
            Key.S when ctrl => SaveSession,
            Key.O when ctrl => Restore,
            Key.R when ctrl => () => Refresh(),
            _ => null
        };
        if (action == null) e.Handled = false;
        else Guard(action);
    }

    private void Input(string title, string initial, string verb, Action<string> accept, bool keepExtension = false)
    {
        var input = new TextBox { Text = initial, MinHeight = 42 };
        void Submit()
        {
            var value = input.Text ?? "";
            CloseDialog();
            accept(value);
        }
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Guard(Submit); } };
        Dialog(title, Stack(12, input, Btn(verb, Submit, true)), 620);
        Dispatcher.UIThread.Post(() =>
        {
            input.Focus();
            int dot = initial.LastIndexOf('.');
            if (keepExtension && dot > 0) { input.SelectionStart = 0; input.SelectionEnd = dot; }
            else input.SelectAll();
        });
    }

    private void PathDialog() => Input("Перейти в папку", Current.DirectoryPath, "Перейти",
        path => { Current.Go(path); Refresh(); });

    private void Filter() => Input("Фильтр по имени", Current.Filter, "Применить",
        filter => { Current.Filter = filter; Refresh(); });

    private void Sort(SortBy sort)
    {
        Current.Descending = Current.Sort == sort && !Current.Descending;
        Current.Sort = sort;
        Refresh();
    }

    private void PanelMenu()
    {
        var list = Stack(8, Label(Current.DirectoryPath, 13, Muted, wrap: true),
            Btn("Ввести путь", PathDialog), Btn("Фильтр по имени", Filter),
            Btn(Current.View == ViewMode.Brief ? "Подробная таблица" : "Краткий список", () =>
            {
                Current.View = Current.View == ViewMode.Details ? ViewMode.Brief : ViewMode.Details;
                CloseDialog();
                Refresh();
            }), Label("Сортировка", 15, bold: true));
        Button SortButton(SortBy s) => Btn(SortNames[(int)s] + (Current.Sort == s ? Current.Descending ? " ↓" : " ↑" : ""),
            () => { CloseDialog(); Sort(s); }, Current.Sort == s);
        list.Children.Add(Row("*,*", Pad(SortButton(SortBy.Name), 0, 0, 4), Pad(SortButton(SortBy.Size), 4)));
        list.Children.Add(Row("*,*", Pad(SortButton(SortBy.Date), 0, 0, 4), Pad(SortButton(SortBy.Type), 4)));
        if (Current.Filter != "")
            list.Children.Add(Btn("Очистить фильтр", () => { Current.Filter = ""; CloseDialog(); Refresh(); }));
        list.Children.Add(Btn("★  Текущая папка", () =>
        {
            State.ToggleStar(Current.DirectoryPath);
            CloseDialog();
            Refresh(State.Favorites.Contains(Current.DirectoryPath) ? "Папка в избранном" : "Папка удалена из избранного");
        }));
        list.Children.Add(Btn(touchSelect[State.Active] ? "Завершить выбор" : "Выбрать несколько", () =>
        {
            touchSelect[State.Active] = !touchSelect[State.Active];
            CloseDialog();
            Draw();
        }));
        Dialog("Панель", list);
    }

    private void Menu()
    {
        var list = Stack(7);
        if (Client.SharedStorage != null)
            list.Children.Add(Btn("Память телефона", () =>
            {
                var root = Client.SharedStorage();
                if (root == null) { Notice("Доступ к файлам", "После выдачи разрешения снова нажмите «Память телефона»."); return; }
                Current.Go(root);
                CloseDialog();
                Refresh();
            }, true));
        else if (OperatingSystem.IsWindows())
            list.Children.Add(Btn("Диски компьютера", () =>
            {
                Dialog("Диски", Stack(8, DriveInfo.GetDrives().Select(d => Btn(d.Name, () =>
                {
                    Current.Go(d.Name); CloseDialog(); Refresh();
                })).ToArray()));
            }));
        list.Children.Add(Btn("Параметры панели", PanelMenu));
        list.Children.Add(Btn("Обновить", () => { CloseDialog(); Refresh(); }));
        list.Children.Add(Btn("Консоль", Terminal));
        list.Children.Add(Btn(State.ShowHidden ? "Скрыть скрытые файлы" : "Показать скрытые файлы", () =>
            { State.ShowHidden = !State.ShowHidden; CloseDialog(); Refresh(); }));
        list.Children.Add(Btn(Dark ? "Светлая тема" : "Тёмная тема", () => { State.Dark = !Dark; CloseDialog(); Refresh(); }));
        list.Children.Add(Btn("Сохранить сеанс", SaveSession));
        list.Children.Add(Btn("Загрузить сеанс", Restore));
        list.Children.Add(Btn("Справка", Help));
        Dialog("Меню", list);
    }

    private void SaveSession()
    {
        void Save() { State.Save(Workspace.ManualFile); CloseDialog(); Refresh("Сеанс сохранён"); }
        if (File.Exists(Workspace.ManualFile)) Confirm("Заменить сохранённый сеанс?", "Заменить", Save);
        else Save();
    }

    private void Restore()
    {
        if (!File.Exists(Workspace.ManualFile)) { Notice("Загрузка", "Сначала сохраните сеанс."); return; }
        Confirm("Восстановить панели, избранное и настройки из файла?", "Загрузить", () =>
        {
            shell.Run("load");
            Refresh("Сеанс восстановлен");
        });
    }

    private void CreateMenu() => Dialog("Создать", Stack(10, Label(Current.DirectoryPath, 13, Muted, wrap: true),
        Btn("Текстовый файл", () => Create(false), true), Btn("Папку", () => Create(true))));

    private void Create(bool directory) => Input(directory ? "Новая папка" : "Новый файл", directory ? "" : "Текст.txt",
        "Создать", name =>
        {
            string path = Files.Child(Current.DirectoryPath, name);
            if (directory) Files.CreateFolder(path);
            else Files.CreateText(path);
            Current.Filter = "";
            Current.SelectOnly(name);
            Refresh("Создано · " + name);
            if (!directory) Editor(path, true);
        });

    private void Rename()
    {
        string path = Selected;
        Input("Новое имя", Path.GetFileName(path), "Переименовать", name =>
        {
            State.Rename(path, name);
            Current.Filter = "";
            Current.SelectOnly(name);
            Refresh("Новое имя · " + name);
        }, keepExtension: File.Exists(path));
    }

    private void ToggleStar()
    {
        string path = Selected;
        State.ToggleStar(path);
        Refresh(State.Favorites.Contains(path) ? "Добавлено в избранное" : "Удалено из избранного");
    }

    private void Favorites()
    {
        var list = Stack(9);
        if (State.Favorites.Count == 0) list.Children.Add(Label("Здесь пока пусто.", 14, Muted));
        foreach (string path in State.Favorites)
        {
            var item = Btn("", () => { CloseDialog(); Visit(path); });
            item.Content = Stack(3, Label(Path.GetFileName(path), 15, bold: true), Label(path, 12, Muted));
            item.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            list.Children.Add(Row("*,Auto", item, Pad(Btn("×", () =>
            {
                State.Favorites.Remove(path); Refresh(); Favorites();
            }, tip: "Убрать из избранного"), 8)));
        }
        Dialog("Избранное", list, 640);
    }

    private void Open() => Visit(Selected);
    private void Visit(string path)
    {
        if (Directory.Exists(path)) { Current.Go(path); Refresh(); }
        else if (Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            Notice("Содержимое ZIP", Files.ZipList(path));
        else Editor(path);
    }

    private void Editor(string path, bool created = false)
    {
        var text = new TextBox
        {
            Text = Files.ReadText(path),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = Math.Clamp(Bounds.Height * .45, 115, 420),
            FontSize = 15
        };
        var actions = Stack(10);
        Button? save = null;
        void Write()
        {
            Files.Edit(path, text.Text ?? "", true);
            CloseDialog();
            Refresh("Файл сохранён");
        }
        save = Btn("Сохранить", () =>
        {
            // Если после создания файл заполнила другая программа, снова спрашиваем.
            if (created && new FileInfo(path).Length == 0) { Write(); return; }
            if (!created && Files.ReadText(path) == text.Text) { CloseDialog(); return; }
            actions.Children.Clear();
            actions.Children.Add(Label("Перезаписать файл?", 15, bold: true));
            actions.Children.Add(Row("*,*", Pad(Btn("Нет", Reset), 0, 0, 4), Pad(Btn("Записать", Write, true), 4)));
        }, true);
        void Reset() { actions.Children.Clear(); actions.Children.Add(save!); }
        Reset();
        Dialog(Path.GetFileName(path), Stack(10, text, actions), 720);
    }

    private void Delete() => Ask(FileAction.Delete);
    private void Transfer(bool move) => Ask(move ? FileAction.Move : FileAction.Copy);

    private async void Ask(FileAction action)
    {
        if (busy) return;
        var paths = lists[State.Active].SelectedItems!.OfType<Entry>().Select(e => e.FullPath).ToArray();
        var destination = State.Other.DirectoryPath;
        busy = true;
        Body.IsEnabled = false;
        try
        {
            var batch = await Task.Run(() => files.Prepare(paths, action, destination));
            Confirm(batch.Question, batch.Verb, () => Execute(batch, paths.Length));
        }
        catch (Exception ex) { Notice("Операция отменена", ex.Message); }
        finally { busy = false; Body.IsEnabled = !IsModal; if (!IsModal) Focus(); }
    }

    private async void Execute(FileBatch batch, int count)
    {
        if (busy) return;
        busy = true;
        Body.IsEnabled = false;
        CancelScans();
        ShowStatus(batch.Verb + "…");
        try
        {
            await Task.Run(batch.Execute);
            Refresh($"Готово · {batch.Verb} · {count} из {count}");
        }
        catch (Exception ex) { Refresh(); Notice("Ошибка операции", ex.Message); }
        finally { busy = false; Body.IsEnabled = !IsModal; if (!IsModal) Focus(); }
    }

    private void MeasureSelected()
    {
        if (lists[State.Active].SelectedItem is not Entry entry) throw new InvalidOperationException("Выберите объект.");
        if (entry.Folder) Measure(entry, true);
        else ShowStatus($"{entry.Name} · {entry.SizeText} ({entry.Size:N0} Б)");
    }

    private void Terminal()
    {
        var output = new TextBox
        {
            Text = shell.Listing(),
            FontSize = 12,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = Math.Clamp(Bounds.Height * .45, 100, 380)
        };
        var input = new TextBox { PlaceholderText = "Команда или help", MinHeight = 42 };
        async void Run()
        {
            if (busy) return;
            if (input.Text?.Trim() == "exit") { CloseDialog(); return; }
            busy = true;
            input.IsEnabled = false;
            try
            {
                var parts = Commands.Split(input.Text ?? "");
                output.Text = await Task.Run(() => shell.Run(parts));
                Refresh();
                input.Text = "";
            }
            catch (ConfirmationRequired q) { output.Text = q.Message + "\nДобавьте --yes в конец команды для подтверждения."; }
            catch (Exception ex) { output.Text = ex.Message; }
            finally
            {
                busy = false;
                input.IsEnabled = true;
                Body.IsEnabled = !IsModal;
                input.Focus();
            }
        }
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Run(); } };
        Dialog("Консоль", Stack(12, output, Row("*,Auto", input, Pad(Btn("Ввод", Run, true), 7))), 780);
    }

    private void Help() => Notice("Справка", """
        Ctrl + щелчок добавляет или снимает выделение, Shift + щелчок выбирает диапазон. На телефоне нажмите ••• → Выбрать несколько. Выделите объекты и подтвердите операцию. Непустую папку удалить нельзя.

        Размер папки подсчитывается при выборе. В подробной таблице он появится в столбце размера. F2 переименовывает один объект.

        Выберите файл одним нажатием. Двойное нажатие или «Открыть» открывает папку, текст UTF-8 до 2 МБ или список ZIP. Копирование и перенос направлены в другую панель. Нажмите на имя папки для ввода пути, на ••• для сортировки, вида и фильтра. Ctrl+D добавляет выделенный объект в избранное или убирает его оттуда. Звезда у имени означает, что объект уже в избранном.

        Сохранение сеанса запоминает открытые папки, выбранные объекты, историю, вид, фильтры, тему и избранное. Загрузка возвращает эти настройки. Содержимое файлов не копируется, удаление файлов не отменяется.

        Tab — смена панели, Backspace — вверх, Enter / F3 / F4 — открыть, F5 — копия, F6 — перенос, F7 — папка, F8 / Del — удаление, пробел — размер. Ctrl+N — файл, Ctrl+D — избранное, Ctrl+L — путь, Ctrl+F — фильтр, Ctrl+R — обновить. Ctrl+S / Ctrl+O — снимок сеанса и загрузка. F1 — справка.
        DuoFiles.Desktop.exe [--left путь] [--right путь] [--demo папка] [--state файл] [--console] [--help]

        """ + "\n" + Commands.Help);
}
