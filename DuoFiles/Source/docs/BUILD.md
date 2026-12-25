# Сборка и запуск

## В Visual Studio Code

Откройте папку с файлом `DuoFiles.slnx` через «Файл → Открыть папку». Установите [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) и расширение C# Dev Kit. Для восстановления пакетов нужен интернет. Используются C# 14 и Avalonia 12.2.2. Версия Avalonia задана в Directory.Build.props.

Встроенный терминал VS Code должен открыться в корне проекта. Запустите команды по очереди.

```powershell
dotnet --version
dotnet run --project DuoFiles.Tests
dotnet run --project DuoFiles.UiTests
dotnet run --project DuoFiles.Desktop
dotnet run --project DuoFiles.Cli
```

Первая команда должна показать версию 10.0.x. Для отладки окна нажмите F5 в VS Code. Сборка, тесты и запуск также есть в «Терминал → Запустить задачу». Для запуска только Windows и тестов достаточно собирать указанные проекты по отдельности. При загрузке всего решения среда также проверяет наличие Android workload.

## Готовая программа Windows x64

```powershell
dotnet publish DuoFiles.Desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/windows
dotnet publish DuoFiles.Cli -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/windows
```

Для запуска на другом ноутбуке скопируйте EXE из `artifacts/windows`. Отладочные файлы PDB не требуются. Файлы Windows не имеют подписи издателя. На компьютере с Windows ARM64 можно заменить идентификатор среды на `win-arm64` и пересобрать проект.

## APK для телефона ARM64

Установите JDK 21 и Android SDK с платформой Android 16 (API 36), Build Tools 36.0.0 и Platform Tools. Их можно установить через Android Studio → SDK Manager. Для сборки нужен API 36, на устройстве поддерживается Android от 11 (API 30), включая Android 15 (API 35). В PowerShell укажите реальные пути к SDK и JDK. Пример ниже предполагает, что переменная JAVA_HOME уже указывает на JDK 21.

```powershell
dotnet workload install android
$env:ANDROID_HOME = "$env:LOCALAPPDATA\Android\Sdk"
$env:JAVA_HOME
dotnet publish DuoFiles.Android -c Release "-p:AndroidSdkDirectory=$env:ANDROID_HOME" "-p:JavaSdkDirectory=$env:JAVA_HOME"
Get-ChildItem DuoFiles.Android/bin/Release -Recurse -Filter "*-Signed.apk"
```

Для ручной установки берите `*-Signed.apk` из каталога `publish`. В проекте задано `android-arm64`. Если используется эмулятор x86-64, требуется сборка с `-r android-x64`. При стандартной учебной сборке APK подписывается локальным отладочным ключом. Разные ключи подписи не позволяют установить новую сборку поверх прежней. Перед удалением старой версии сохраните важные данные вне папки приложения. Для публикации понадобится собственный постоянный ключ, который нельзя добавлять в Git.

## Личный репозиторий

Папка подготовлена как самостоятельный проект. На своём аккаунте создайте пустой приватный репозиторий, затем в VS Code откройте «Управление версиями» и воспользуйтесь публикацией или привяжите его через Git. Если распаковали архив исходников, выполните в этой папке после подстановки своего адреса следующие команды.

```powershell
git init -b main
git add .
git commit -m "DuoFiles. Первая версия"
git remote add origin https://github.com/YOUR_LOGIN/DuoFiles.git
git push -u origin main
```

Файлы сборки, папки bin, obj, artifacts и ключи исключены через .gitignore. Для сдачи приложите ссылку на репозиторий и отдельно готовые сборки. Перед защитой пройдите [сценарий показа](DEMO.md).
