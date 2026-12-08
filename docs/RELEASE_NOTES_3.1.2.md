# Workshop OS 3.1.2 — Stability & Completion

Patch release over 3.1.1 focused on connect-screen launch reliability and rebuild hygiene.

## Highlights

- **Connect screen** — removed remaining `TextBlock.Text="{x:Bind ...}"` (and nested Button / DataTemplate) compiled binds that threw `InvalidCastException` (`WinRT.IInspectable` → `Microsoft.UI.Xaml.Controls.TextBlock`) on launch. Labels use classic `{Binding}` via `DataContext`.
- **Build script** — `scripts/build-client-sync-github.ps1` always `git fetch` / pulls latest (main or `-ForceMain`) and prints HEAD before rebuilding the client.

## Compatibility

- Client and server API compatibility line: **3.1**
- Discovery port: **4782/udp**
- API port: **4781/tcp**
