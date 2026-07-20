# ChatGPT Computer Use Fix for Windows 10

[![Build](https://github.com/shiroshy/ChatGPT_Computer_Use_Fix/actions/workflows/build.yml/badge.svg)](https://github.com/shiroshy/ChatGPT_Computer_Use_Fix/actions/workflows/build.yml)
[![Latest release](https://img.shields.io/github/v/release/shiroshy/ChatGPT_Computer_Use_Fix)](https://github.com/shiroshy/ChatGPT_Computer_Use_Fix/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

## Version 2: ChatGPT via OpenAI Secure MCP Tunnel

Version 2 keeps the Windows desktop server private and connects it to ChatGPT through the official outbound-only [OpenAI Secure MCP Tunnel](https://developers.openai.com/api/docs/guides/secure-mcp-tunnels). No inbound firewall port or public MCP URL is required.

Requirements:

- Windows 10 x64 and the self-contained `Win10DesktopMcp.exe` build;
- a tunnel created at [OpenAI Platform → Tunnels](https://platform.openai.com/settings/organization/tunnels);
- a runtime API key with **Tunnels Read + Use**;
- ChatGPT developer mode access.

Save the runtime key in a local text file, then run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-ChatGPT.ps1 `
  -TunnelId "tunnel_0123456789abcdef0123456789abcdef" `
  -RuntimeKeyFile "$HOME\Desktop\token.txt"
```

The installer downloads the latest official `openai/tunnel-client`, verifies its SHA-256, copies the key into a user-only ACL-protected file, starts a managed tunnel runtime, and registers logon autostart. It never prints the key or places it in process arguments.

In ChatGPT, open **Settings → Plugins → +**, choose **Tunnel**, select the tunnel, set authentication to **No authentication**, acknowledge the custom MCP warning, and connect the app.

To run the same binary as a private Streamable HTTP MCP server instead of STDIO:

```powershell
.\Win10DesktopMcp.exe --http
# Health: http://127.0.0.1:2091/healthz
# MCP:    http://127.0.0.1:2091/mcp
```

Uninstall the local runtime and autostart without deleting the OpenAI tunnel or ChatGPT app:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Uninstall-ChatGPT.ps1
```

`Win10DesktopMcp` — локальный STDIO MCP-сервер, который возвращает Codex возможность видеть и управлять рабочим столом на Windows 10.

Встроенный Computer Use может падать на Windows 10 22H2 build 19045 с ошибкой `0x80004002 E_NOINTERFACE`, когда реализация ожидает API `Windows.Graphics.Capture`, отсутствующий в этой версии Windows. Этот сервер не использует WinRT capture API:

- скриншоты: GDI `BitBlt` + `CAPTUREBLT`;
- мышь и клавиатура: User32 `SendInput`;
- окна и мониторы: User32;
- протокол: официальный C# SDK Model Context Protocol;
- транспорт: локальный STDIO.

Проект проверен на Windows 10 22H2 build 19045. Self-contained сборка `win-x64` не требует установленного .NET Runtime.

> [!WARNING]
> Сервер управляет реальным рабочим столом: клики, ввод и сочетания клавиш могут менять данные в открытых приложениях. Оставляйте `default_tools_approval_mode = "writes"` или включайте read-only режим.

## Установка готовой сборки

1. Скачайте архив `Win10DesktopMcp-<version>-win-x64.zip` со страницы [Releases](https://github.com/shiroshy/ChatGPT_Computer_Use_Fix/releases/latest).
2. Распакуйте его в постоянную папку, например `C:\Tools\Win10DesktopMcp`.
3. Откройте PowerShell в этой папке и проверьте захват экрана:

```powershell
.\dist\win-x64\Win10DesktopMcp.exe --self-test
```

4. Зарегистрируйте сервер в Codex:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Codex.ps1
```

5. Полностью перезапустите Codex. Сервер появится под именем `computer_use_fix` в **Settings → MCP servers** и в `/mcp`.

Установщик обновляет `%USERPROFILE%\.codex\config.toml` и предварительно создаёт backup существующего файла.

### Read-only режим

Скриншоты и информация об окнах доступны, но ввод и фокусировка блокируются:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Codex.ps1 -DisableInput
```

### Удаление регистрации

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Uninstall-Codex.ps1
```

Сами файлы сервера при этом не удаляются.

## Добавление через настройки Codex

Откройте **Settings → MCP servers → Add server** и укажите:

| Поле | Значение |
|---|---|
| Name | `computer_use_fix` |
| Transport | `STDIO` |
| Command | полный путь к `dist\win-x64\Win10DesktopMcp.exe` |
| Arguments | оставить пустым |
| Working directory | можно оставить пустым |

Если интерфейс предлагает approval mode, выберите `Writes`. Сохраните сервер и перезапустите Codex.

## Ручная конфигурация

Добавьте в `%USERPROFILE%\.codex\config.toml`:

```toml
[mcp_servers.computer_use_fix]
command = "C:\\Tools\\Win10DesktopMcp\\dist\\win-x64\\Win10DesktopMcp.exe"
enabled = true
required = true
startup_timeout_sec = 15
tool_timeout_sec = 60
default_tools_approval_mode = "writes"
```

Для жёсткого отключения ввода:

```toml
[mcp_servers.computer_use_fix.env]
WIN10_DESKTOP_MCP_DISABLE_INPUT = "1"
```

## Доступные инструменты

| MCP tool | Назначение |
|---|---|
| `desktop_screenshot` | PNG всего виртуального экрана или региона, курсор и преобразование координат |
| `desktop_info` | Windows build, мониторы, рабочие области, курсор и foreground window |
| `desktop_cursor_position` | Текущие физические координаты курсора |
| `desktop_mouse_move` | Мгновенное или плавное перемещение мыши |
| `desktop_mouse_click` | Click/double-click: left, right, middle, X1, X2 |
| `desktop_mouse_button` | Отдельные mouse down/up |
| `desktop_mouse_drag` | Drag с гарантированным отпусканием кнопки |
| `desktop_mouse_scroll` | Вертикальный и горизонтальный wheel input |
| `desktop_type_text` | Unicode-ввод через `KEYEVENTF_UNICODE`, без clipboard |
| `desktop_key_press` | Клавиши и chords: `CTRL+L`, `ALT+F4`, `SHIFT+TAB` |
| `desktop_key_state` | Отдельные key down/up |
| `desktop_window_list` | Видимые top-level окна, HWND, PID, class и bounds |
| `desktop_window_foreground` | Информация об активном окне |
| `desktop_window_focus` | Restore/focus по HWND или части title |
| `desktop_wait` | Отменяемое ожидание до 30 секунд |

Все координаты задаются в физических пикселях виртуального экрана. На мониторах слева или выше primary display значения могут быть отрицательными.

По умолчанию полный screenshot уменьшается максимум до 1920×1200. Ответ содержит формулу преобразования пикселей изображения обратно в координаты ввода:

```text
inputX = capture.x + imageX / image.scaleX
inputY = capture.y + imageY / image.scaleY
```

Передайте `maxWidth=0` и `maxHeight=0`, чтобы получить исходное разрешение.

## Сборка из исходников

Требуется [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
git clone https://github.com/shiroshy/ChatGPT_Computer_Use_Fix.git
cd ChatGPT_Computer_Use_Fix
dotnet build .\Win10DesktopMcp.csproj -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File .\Publish.ps1
```

Результат: `dist\win-x64\Win10DesktopMcp.exe` — single-file self-contained executable без trimming. `Publish.ps1` также запускает GDI self-test.

## Самопроверка

```powershell
.\dist\win-x64\Win10DesktopMcp.exe --version
.\dist\win-x64\Win10DesktopMcp.exe --self-test
```

Перед публикацией сервер был проверен настоящим MCP-клиентом на официальном C# SDK:

- STDIO initialize/handshake;
- обнаружение всех 15 tools;
- получение `image/png` content block;
- GDI-захват двухмониторного виртуального экрана;
- enumeration окон и позиция курсора;
- `SetCursorPos` и безопасный тест `SendInput`;
- реальный Unicode-ввод и сохранение файла в Блокноте.

## Ограничения Windows

- Сервер должен работать в той же интерактивной пользовательской сессии, которой управляет.
- Lock screen и secure desktop UAC недоступны обычному `asInvoker`-процессу.
- UIPI блокирует ввод из non-elevated процесса в elevated-приложение.
- DRM/protected video и некоторые hardware overlays могут возвращать чёрную область.
- Windows и SmartScreen могут показывать предупреждение для неподписанного executable. Проверяйте SHA-256 рядом с release asset или собирайте проект самостоятельно.

## Обновление зависимостей

```powershell
dotnet list .\Win10DesktopMcp.csproj package --outdated
dotnet list .\Win10DesktopMcp.csproj package --vulnerable --include-transitive
```

Используются [официальный C# SDK MCP](https://www.nuget.org/packages/ModelContextProtocol/), [документация Codex по MCP](https://learn.chatgpt.com/docs/extend/mcp) и [.NET MCP quickstart](https://learn.microsoft.com/dotnet/ai/quickstarts/build-mcp-server).

## Лицензия

[MIT](LICENSE)
