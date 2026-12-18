# Open-Space

<div align="center">

[![Steam](https://img.shields.io/badge/Steam-Store-blue?style=for-the-badge)](https://store.steampowered.com/app/1255460/Space_Station_14/)
[![Скачать клиент](https://img.shields.io/badge/Client-Download-purple?style=for-the-badge)](https://spacestation14.com/about/download/)
[![EN: English README](https://img.shields.io/badge/LANGUAGE-EN-1a7f37?style=for-the-badge&labelColor=555555)](./README-EN.md)

[Репозиторий](https://github.com/Russian-Colonial-Marines/open-space) · [Лицензия](./LICENSE-AGPLv3.TXT)

</div>

## О проекте

**Open-Space** — форк [Arcane Station](https://github.com/ArcaneSS14/arcane-new). Arcane основан на [Trauma Station](https://github.com/Trauma-Station/Trauma-Station) и использует движок [QuietToolbox](https://github.com/Trauma-Station/QuietToolbox). В основе проекта лежат [Space Station 14](https://github.com/space-wizards/space-station-14) и [Goob Station](https://github.com/Goob-Station/Goob-Station). Arcane вырос из русскоязычного [Orion Station 14](https://github.com/AtaraxiaSpaceFoundation/Orion-Station-14) и вдохновлён [/tg/station](https://github.com/tgstation/tgstation) и [Shiptest](https://github.com/shiptest-ss13/Shiptest).

<div align="center">

## Сборка и запуск

</div>

### Требования

- [Git](https://git-scm.com/downloads).
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) версии 10.0.100 или новее в линейке 10.0, как указано в [`global.json`](./global.json).

После установки проверьте, что терминал видит Git и SDK: `git --version` и `dotnet --list-sdks`.

> [!TIP]
> Для локального запуска используйте конфигурацию `Tools`, как в командах ниже. `Debug` пригодится для отладки, а `Release` включает оптимизации. Если меняете конфигурацию, укажите её и при сборке, и при запуске обоих проектов.

### Windows

Откройте PowerShell. Если установили Git или SDK только что, откройте новое окно, чтобы обновился `PATH`.

> **1. Клонируйте Open-Space.** Выполните команду в папке, где хотите сохранить исходники.

```powershell
git clone https://github.com/Russian-Colonial-Marines/open-space.git
```

> **2. Загрузите движок.** Перейдите в папку проекта и инициализируйте подмодули, включая QuietToolbox.

```powershell
cd open-space
git submodule update --init --recursive
```

> **3. Соберите проект.** Первый запуск команды также скачает зависимости NuGet.

```powershell
dotnet build SpaceStation14.slnx -c Tools
```

> **4. Запустите сервер.** Оставьте терминал открытым и дождитесь завершения запуска.

```powershell
dotnet run --project Content.Trauma.Server/Content.Trauma.Server.csproj -c Tools
```

> **5. Запустите клиент.** Откройте второй терминал в папке `open-space`. Команда запустит клиент и подключит его к локальному серверу.

```powershell
dotnet run --project Content.Trauma.Client/Content.Trauma.Client.csproj -c Tools -- --connect --connect-address localhost:1212
```

### Linux / macOS

**Linux:** установите SDK по [инструкции для своего дистрибутива](https://learn.microsoft.com/en-us/dotnet/core/install/linux). Для клиента откройте терминал в графическом сеансе.

**macOS:** установите [SDK для macOS](https://learn.microsoft.com/en-us/dotnet/core/install/macos): Arm64 для Apple Silicon или x64 для Intel. Если при запуске `git` система предлагает установить инструменты командной строки Apple, установите их и снова откройте Terminal.

> **1. Клонируйте Open-Space.** Выполните команду в папке, где хотите сохранить исходники.

```bash
git clone https://github.com/Russian-Colonial-Marines/open-space.git
```

> **2. Загрузите движок.** Перейдите в папку проекта и инициализируйте подмодули, включая QuietToolbox.

```bash
cd open-space
git submodule update --init --recursive
```

> **3. Соберите проект.** Первый запуск команды также скачает зависимости NuGet.

```bash
dotnet build SpaceStation14.slnx -c Tools
```

> **4. Запустите сервер.** Оставьте терминал открытым и дождитесь завершения запуска.

```bash
dotnet run --project Content.Trauma.Server/Content.Trauma.Server.csproj -c Tools
```

> **5. Запустите клиент.** Откройте второй терминал в папке `open-space`. Команда запустит клиент и подключит его к локальному серверу.

```bash
dotnet run --project Content.Trauma.Client/Content.Trauma.Client.csproj -c Tools -- --connect --connect-address localhost:1212
```

Если клиент открылся, но не подключился, дождитесь запуска сервера и подключитесь вручную к `localhost:1212`. Если исходники уже скачаны, повторно клонировать репозиторий не нужно: начните со второго шага.

## Как помочь

Задачи на [GitHub](https://github.com/Russian-Colonial-Marines/open-space/issues). Перед первым PR загляните в [CONTRIBUTING.md](./CONTRIBUTING.md) и [шаблон PR](./.github/PULL_REQUEST_TEMPLATE.md).

<div align="center">

## Лицензия

</div>

Весь код проекта распространяется по лицензии [AGPL-3.0](LICENSE-AGPLv3.TXT) или любой более поздней версии. Для каждого файла вариант двойного лицензирования указан в заголовке по спецификации REUSE или в отдельном файле `.license`. Двойное лицензирование упрощает использование отдельных частей кода в проектах, которые не используют AGPL: они могут взять эти части на условиях альтернативной лицензии.

Большинство медиафайлов распространяется по лицензии [CC-BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/), если не указано иное. Лицензия и сведения об авторских правах указаны в файле метаданных ресурса. [Пример](https://github.com/space-wizards/space-station-14/blob/master/Resources/Textures/Objects/Tools/crowbar.rsi/meta.json).

Перед отправкой вклада в Open-Space прочитайте [CLA, унаследованное от апстрима](./LICENSE-CLA.TXT). Действующий текст называет Arcane SS14 Organization. Это описание не меняет сторону соглашения или его условия.

> [!NOTE]
> Некоторые ресурсы распространяются по некоммерческой лицензии [CC-BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/) или аналогичным некоммерческим лицензиям. Если вы хотите использовать проект в коммерческих целях, эти ресурсы нужно удалить.
