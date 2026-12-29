// Diagnóstico da fase 1: este PC deixa um app não empacotado ler notificações?
// Mostra só quantidades e nomes de apps, nunca o conteúdo das notificações.
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

var listener = UserNotificationListener.Current;
Report("status inicial", () => listener.GetAccessStatus().ToString());
await ReportAsync("pedido de acesso", async () => (await listener.RequestAccessAsync()).ToString());
await ReportAsync("leitura", async () =>
{
    var items = await listener.GetNotificationsAsync(NotificationKinds.Toast);
    var apps = items.GroupBy(AppName).Select(g => $"{g.Key} x{g.Count()}");
    return $"{items.Count} notificações [{string.Join(", ", apps)}]";
});
Report("evento em tempo real", () =>
{
    listener.NotificationChanged += OnChanged;
    listener.NotificationChanged -= OnChanged;
    return "disponível";
});

static void OnChanged(UserNotificationListener sender, UserNotificationChangedEventArgs args) { }

static string AppName(UserNotification item)
{
    try { return item.AppInfo?.DisplayInfo.DisplayName ?? "(sem nome)"; }
    catch (Exception ex) { return $"(erro {ex.HResult:X8})"; }
}

static void Report(string step, Func<string> action)
{
    try { Console.WriteLine($"{step}: {action()}"); }
    catch (Exception ex) { Console.WriteLine($"{step}: FALHOU {ex.GetType().Name} {ex.HResult:X8} {ex.Message}"); }
}

static async Task ReportAsync(string step, Func<Task<string>> action)
{
    try { Console.WriteLine($"{step}: {await action()}"); }
    catch (Exception ex) { Console.WriteLine($"{step}: FALHOU {ex.GetType().Name} {ex.HResult:X8} {ex.Message}"); }
}
