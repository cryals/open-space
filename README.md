<div align="center">

<picture>
  <source media="(prefers-color-scheme: light)" srcset="./.github/assets/readme-logo-light.png">
  <img alt="Open-Space" width="600" src="./.github/assets/readme-logo.png">
</picture>

**Русскоязычный форк Space Station 14 на базе Trauma Station**

[![GitHub](https://img.shields.io/badge/GitHub-Open--Space-24292f?style=for-the-badge&logo=github&logoColor=white)](https://github.com/Russian-Colonial-Marines/open-space)
[![.NET SDK](https://img.shields.io/badge/.NET%20SDK-10-512bd4?style=for-the-badge&logo=dotnet&logoColor=white)](./global.json)
[![Steam](https://img.shields.io/badge/Steam-SS14-1b2838?style=for-the-badge&logo=steam&logoColor=white)](https://store.steampowered.com/app/1255460/Space_Station_14/)

[О проекте](#о-проекте) · [Быстрый старт](#быстрый-старт) · [Участие](#участие) · [Ресурсы для разработчиков](#ресурсы-для-разработчиков) · [Лицензия](#лицензия) · [English](./README-EN.md)

</div>

---

## О проекте

**Open-Space** — форк [Arcane Station](https://github.com/ArcaneSS14/arcane-new). Arcane, в свою очередь, форк [Trauma Station](https://github.com/Trauma-Station/Trauma-Station) на движке [QuietToolbox](https://github.com/Trauma-Station/QuietToolbox).

В основе лежат [Space Station 14](https://github.com/space-wizards/space-station-14) и [Goob Station](https://github.com/Goob-Station/Goob-Station). Через Arcane проект наследует опыт русскоязычного [Orion Station 14](https://github.com/AtaraxiaSpaceFoundation/Orion-Station-14) и идеи [/tg/station](https://github.com/tgstation/tgstation) и [Shiptest](https://github.com/shiptest-ss13/Shiptest).

## Быстрый старт

Нужны [Git](https://git-scm.com/downloads) и [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) версии **10.0.100 или новее в линейке 10.0**. Точная версия указана в [`global.json`](./global.json).

**Windows:** PowerShell. **Linux:** [установка SDK](https://learn.microsoft.com/en-us/dotnet/core/install/linux), клиент запускайте в графическом сеансе. **macOS:** [установка SDK](https://learn.microsoft.com/en-us/dotnet/core/install/macos), Arm64 для Apple Silicon или x64 для Intel.

### 1. Скачать и собрать

```sh
git clone https://github.com/Russian-Colonial-Marines/open-space.git
cd open-space
git submodule update --init --recursive
dotnet build SpaceStation14.slnx -c Tools
```

### 2. Запустить сервер

```sh
dotnet run --project Content.Trauma.Server/Content.Trauma.Server.csproj -c Tools
```

### 3. Запустить клиент

Откройте второй терминал в папке `open-space` после запуска сервера.

```sh
dotnet run --project Content.Trauma.Client/Content.Trauma.Client.csproj -c Tools -- --connect --connect-address localhost:1212
```

Если клиент не подключился автоматически, дождитесь запуска сервера и подключитесь вручную к `localhost:1212`.

> [!TIP]
> Для локального запуска используется конфигурация `Tools`. Если выбираете `Debug` или `Release`, укажите её и при сборке, и при запуске обоих проектов.

## Участие

Нашли баг или хотите предложить идею? [Откройте задачу](https://github.com/Russian-Colonial-Marines/open-space/issues/new/choose). Перед первым PR прочитайте [правила участия](./CONTRIBUTING.md) и [шаблон PR](./.github/PULL_REQUEST_TEMPLATE.md).

[Скачать клиент SS14](https://spacestation14.com/about/download/) · [Документация SS14](https://docs.spacestation14.io/)

## Ресурсы для разработчиков

| Ресурс | Описание |
| --- | --- |
| [GitHub](https://github.com/Russian-Colonial-Marines/open-space) | Исходный код, задачи и PR. |
| [Правила участия](./CONTRIBUTING.md) | Руководство для контрибьюторов. |

## Лицензия

Весь код проекта распространяется по лицензии [AGPL-3.0](LICENSE-AGPLv3.TXT) или любой более поздней версии. Для каждого файла вариант двойного лицензирования указан в заголовке по спецификации REUSE или в отдельном файле `.license`. Двойное лицензирование упрощает использование отдельных частей кода в проектах, которые не используют AGPL: они могут взять эти части на условиях альтернативной лицензии.

Большинство медиафайлов распространяется по лицензии [CC-BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/), если не указано иное. Лицензия и сведения об авторских правах указаны в файле метаданных ресурса. [Пример](https://github.com/space-wizards/space-station-14/blob/master/Resources/Textures/Objects/Tools/crowbar.rsi/meta.json).

В [лицензионном соглашении с участниками (CLA)](LICENSE-CLA.TXT) стороной соглашения указан Open-Space. Вопросы по лицензированию: [als@stopco.ru](mailto:als@stopco.ru).

> [!NOTE]
> Некоторые ресурсы распространяются по некоммерческой лицензии [CC-BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/) или аналогичным некоммерческим лицензиям. Если вы хотите использовать проект в коммерческих целях, эти ресурсы нужно удалить.
