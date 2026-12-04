# Repository Guidelines

## Project Structure and Module Organization

TrayChrome is a Windows system-tray browser built with WPF and WebView2. `TrayChrome.csproj` targets `net9.0-windows10.0.17763.0`. Application startup and tray integration live in `App.xaml.cs` and the `App.*.cs` partials. Window layouts are in root-level `.xaml` files with matching `.xaml.cs` code-behind. Browser features are grouped in partials such as `MainWindow.Tabs.cs` and `MainWindow.Zoom.cs`. `Resources/` contains the shared theme, icons, and embedded start page. `scratch/check_webview.cs` is a WebView2 API inspection utility.

## Build and Run

Use PowerShell on Windows with the .NET 9 SDK or newer and the WebView2 Runtime. Run these commands from the repository root.

- `dotnet build .\TrayChrome.csproj` restores NuGet dependencies and builds the Debug executable.
- `dotnet run --project .\TrayChrome.csproj -- --open` builds and launches the app with its window visible.
- `.\pack.ps1 -NoPrompt` publishes framework-dependent and self-contained single-file Windows x64 releases under `publish/`. Both require WebView2. The framework-dependent edition also requires the .NET 9 Desktop Runtime (x64).

`pack1.ps1` deploys locally to `C:\AAA\Traychrome`. It stops instances running from that location and replaces the executable.

## Coding Style and Naming

Use four-space indentation and put C# opening braces on a new line. Follow the `TrayChrome` namespace, PascalCase for types, methods, and properties, and the surrounding class's naming for private fields. Keep XAML event bindings in sync with their handlers and follow the `Window.Feature.cs` pattern for feature-specific partials.

## Testing

Run manual smoke tests on Windows after building. Verify the affected workflow, such as showing and hiding the window from the tray, switching tabs with keyboard shortcuts, or retaining settings after a restart. For startup failures, check `%LOCALAPPDATA%\TrayChrome\logs\`.

## Commits and Pull Requests

Recent commit subjects are short, often `update` with a feature or version. Prefer a concise subject that names the change. Describe the behavior change and verification steps in the pull request, link related issues when available, and include screenshots for visible UI changes.
