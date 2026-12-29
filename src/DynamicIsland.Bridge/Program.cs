// O navegador abre este programa e conversa com ele por stdin/stdout. Ele só repassa as
// mensagens para a ilha, e espera por ela se estiver fechada. Encerra junto com o navegador.
using DynamicIsland.Bridge;

using var input = Console.OpenStandardInput();
using var output = Console.OpenStandardOutput();
await new BridgeRelay(input, output).RunAsync();
