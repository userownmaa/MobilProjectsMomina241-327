using DuoFiles.Core;
using System.IO.Compression;

int passed = 0;
void Check(bool ok, string title)
{
    if (!ok) throw new Exception("Ошибка: " + title);
    Console.WriteLine("✓ " + title);
    passed++;
}
void Fails<T>(Action action, string title) where T : Exception
{
    try { action(); }
    catch (T) { Check(true, title); return; }
    throw new Exception("Не получена ожидаемая ошибка: " + title);
}

string root = Directory.CreateTempSubdirectory("DuoTests-").FullName;
try
{
    var state = Workspace.Demo(root);
    var files = new Files();
    var shell = new Commands(state, files);
    string left = state.Here.DirectoryPath, right = state.Other.DirectoryPath;
    string L(string item) => Path.Combine(left, item);
    string R(string item) => Path.Combine(right, item);
    string Run(string line) => shell.Run(Commands.Split(line));

    Check(Run("ls").Contains("Документы") && Run("ls").Contains("Копии"), "Две панели");
    Run("cd Заметки");
    Check(state.Other.DirectoryPath == right && state.Here.DirectoryPath == L("Заметки"), "Независимая навигация");
    Run("up"); Run("back");
    Check(state.Here.DirectoryPath == L("Заметки"), "История");
    Run("up");
    Fails<DirectoryNotFoundException>(() => Run("cd нет-такой-папки"), "Ошибка пути");
    Check(state.Here.DirectoryPath == left, "Сохранение пути при ошибке");
    Run("new \"мой файл.txt\"");
    Fails<IOException>(() => Run("new \"мой файл.txt\""), "Конфликт имён");
    Fails<ArgumentException>(() => Run("new ../outside.txt"), "Имя не может содержать путь");
    Fails<ConfirmationRequired>(() => Run("edit \"мой файл.txt\" текст"), "Подтверждение записи");
    Run("edit \"мой файл.txt\" \"тест 123\" --yes");
    Check(Run("cat \"мой файл.txt\"") == "тест 123", "Чтение и запись UTF-8");
    int progress = 0;
    files.Progress += _ => progress++;
    Fails<ConfirmationRequired>(() => Run("cp \"мой файл.txt\""), "Копирование требует согласия");
    Run("cp \"мой файл.txt\" --yes");
    Check(progress > 0 && File.ReadAllText(R("мой файл.txt")) == "тест 123", "Копирование с прогрессом");
    Fails<ConfirmationRequired>(() => Run("cp \"мой файл.txt\""), "Подтверждение замены");
    Run("edit \"мой файл.txt\" \"новая версия\" --yes");
    Run("mv \"мой файл.txt\" --yes");
    Check(!File.Exists(L("мой файл.txt")) && File.ReadAllText(R("мой файл.txt")) == "новая версия", "Перенос с заменой");
    Run("cp Заметки --yes");
    Check(files.Size(R("Заметки")) == new FileInfo(L(Path.Combine("Заметки", "Идеи.md"))).Length, "Рекурсивное копирование и размер");
    Fails<IOException>(() => files.Transfer(L("Заметки"), L("Заметки"), false), "Запрет копирования внутрь себя");
    Fails<IOException>(() => files.Transfer(L("План.txt"), left, true, true), "Совпадение источника и назначения");
    Fails<IOException>(() => Run("del Заметки --yes"), "Непустой каталог защищён");
    Run("mkdir пустая");
    Fails<ConfirmationRequired>(() => Run("del пустая"), "Подтверждение удаления");
    Run("del пустая --yes");
    Check(!Directory.Exists(L("пустая")), "Удаление пустой папки");
    Check(!Run("ls").Contains(".скрытый") && Run("hidden").Contains(".скрытый"), "Скрытые файлы");
    Run("filter План");
    Check(state.Here.List(false).Single().Name == "План.txt", "Фильтр имени");
    Run("filter"); Run("sort size desc"); Run("view brief");
    var lengths = state.Here.List(true).Where(e => !e.Folder).Select(e => e.Size).ToList();
    Check(lengths.SequenceEqual(lengths.OrderDescending()), "Сортировка");
    Run("fav add Данные.json");
    Check(Run("fav").Contains("Данные.json"), "Добавление файла в избранное");
    Run("fav remove 5");
    Check(!Run("fav").Contains("Данные.json"), "Удаление из избранного");
    Run("theme"); Run("tab"); Run("save state.json");
    Run("view brief"); Run("load state.json");
    Check(shell.State.Dark && shell.State.ShowHidden && shell.State.Active == 1
        && shell.State.Other.View == ViewMode.Brief && shell.State.Here.View == ViewMode.Details
        && shell.State.Other.Descending && shell.State.Favorites.SequenceEqual(state.Favorites), "Восстановление JSON");
    Run("del \"мой файл.txt\" --yes");
    Check(!File.Exists(R("мой файл.txt")), "Удаление файла");
    File.WriteAllBytes(R("binary"), [1, 0, 2]);
    Fails<IOException>(() => Run("cat binary"), "Защита двоичных данных");
    ZipFile.CreateFromDirectory(L("Заметки"), R("test.zip"));
    Check(Run("zip test.zip").Contains("Идеи.md"), "Просмотр ZIP");
    Fails<InvalidDataException>(() => { File.WriteAllText(R("bad.json"), "{\"Version\":-1}"); Run("load bad.json"); }, "Проверка формата состояния");
    string auto = Path.Combine(root, "session.json");
    var fresh = Workspace.OpenDefault(auto, out string info);
    Check(info == "" && Directory.Exists(fresh.Here.DirectoryPath), "Первый запуск без файла сеанса");
    File.WriteAllText(auto, "{}");
    Workspace.OpenDefault(auto, out info);
    Check(info != "" && Directory.GetFiles(root, "*.bak").Any(f => File.ReadAllText(f) == "{}"),
        "Сохранение исходного файла при ошибке формата");
    Workspace.OpenDefault(auto, out info);
    Check(info == "", "Повторный запуск без предупреждений");
    File.WriteAllText(auto, "{");
    state.Dark = true;
    state.Save(auto + ".recovery");
    var recovered = Workspace.OpenDefault(auto, out info);
    Check(info != "" && recovered.Dark && Workspace.Load(auto).Dark, "Возврат настроек из старой резервной записи");
    Run("left");
    Run("new A.txt");
    Run("mkdir Empty");
    Fails<ConfirmationRequired>(() => Run("mv A.txt Empty"), "Групповой перенос требует согласия");
    Check(File.Exists(L("A.txt")) && !File.Exists(R("A.txt")), "Отмена без изменений");
    Run("cp A.txt Empty --yes");
    Check(File.Exists(R("A.txt")) && Directory.Exists(R("Empty")), "Папка и файл скопированы");
    Fails<IOException>(() => Run("del A.txt Заметки --yes"), "Предварительная проверка непустой папки");
    Check(File.Exists(L("A.txt")), "До завершения проверки группа не меняется");
    Run("right"); Run("del A.txt Empty --yes");
    Check(!File.Exists(R("A.txt")) && !Directory.Exists(R("Empty")), "Удаление группы");
    Run("left"); Run("mv A.txt Empty --yes");
    Check(!File.Exists(L("A.txt")) && !Directory.Exists(L("Empty")) && Directory.Exists(R("Empty")) && File.Exists(R("A.txt")), "Перенос группы");
    Run("right"); Run("rename A.txt \"Мой файл.md\"");
    Check(File.Exists(R("Мой файл.md")) && !File.Exists(R("A.txt")), "Переименование файла с пробелами");
    Fails<IOException>(() => Run("rename Empty Архив"), "Переименование не затирает другое имя");
    Fails<ArgumentException>(() => Run("rename Empty ../Имя"), "Запрет пути при переименовании");
    Run("left"); Run("fav add Заметки");
    shell.State.Other.Go(L("Заметки"));
    Run("rename Заметки Идеи");
    Check(shell.State.Other.DirectoryPath == L("Идеи") && shell.State.Favorites.Contains(L("Идеи"))
        && File.Exists(L(Path.Combine("Идеи", "Идеи.md"))), "Переименование папки и обновление путей");
    Fails<OperationCanceledException>(() => files.Size(L("Идеи"), new CancellationToken(true)), "Прерывание расчёта");
    var pending = files.Prepare([L("План.txt")], FileAction.Copy, right);
    File.WriteAllText(R("План.txt"), "новый");
    Fails<IOException>(pending.Execute, "Защита нового файла, появившегося после подтверждения");
    Check(File.ReadAllText(R("План.txt")) == "новый", "Посторонний файл не затёрт");
    Check(files.Prepare([L("План.txt")], FileAction.Copy, right).Question.Contains("заменить существующий"), "Указание замены в вопросе");
    Console.WriteLine($"Успешно: {passed}");
}
finally { Directory.Delete(root, true); }
