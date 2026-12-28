using Kavalan.Core;
using ReverseProxyServer.Core;
using ReverseProxyServer.Core.Enums.ProxyEnums;
using ReverseProxyServer.Core.Helpers;
using ReverseProxyServer.Data.DTO;
using ReverseProxyServer.Extensions.AbuseIPDB;
using ReverseProxyServer.Extensions.AbuseIPDB.Data;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace ReverseProxyServer
{
    internal class ConsoleHelper()
    {
        internal async Task<string> GetStatistics(IConsoleManager consoleManager, ReverseProxy reverseProxy, Instance instance)
        {
            List<Connection> connections = await consoleManager.GetConnections(instance.InstanceId);
            long apiRequestsForInstance = await consoleManager.GetApiConnectionsForInstance(instance.StartTime);

            // Calculate statistics once to avoid multiple LINQ operations
            var forwardConnections = connections.Count(s => s.ProxyType == ReverseProxyType.Forward.ToString());
            var honeypotConnections = connections.Count(s => s.ProxyType == ReverseProxyType.HoneyPot.ToString());

            var statisticsResult = new StringBuilder(4096);

            // Header section
            statisticsResult.AppendLine("ReverseProxy statistics");
            statisticsResult.AppendLine("-----------------------");
            statisticsResult.AppendLine($"Uptime: Running for {reverseProxy.StartedOn.CalculateLastSeen()}");
            statisticsResult.AppendLine($"API connections: {apiRequestsForInstance:N0}");
            statisticsResult.AppendLine($"Proxy connections: {forwardConnections:N0}");
            statisticsResult.AppendLine($"Honeypot connections: {honeypotConnections:N0}");
            statisticsResult.AppendLine($"Total connections: {reverseProxy.TotalConnectionsReceived:N0}");
            statisticsResult.AppendLine();

            // Active connections section - use efficient string building
            AppendActiveConnections(statisticsResult, reverseProxy);
            statisticsResult.AppendLine();

            // Group by remote IPs efficiently
            var groupByRemoteIPs = connections
                .GroupBy(stat => stat.RemoteAddress)
                .Select(group => new { 
                    RemoteAddress = group.Key, 
                    Count = group.Count(), 
                    LastConnectTime = group.Max(stat => stat.ConnectionTime) 
                })
                .OrderByDescending(group => group.Count)
                .ToList(); // Materialize once to avoid multiple enumeration

            statisticsResult.AppendLine($"Hits by Unique IPs [{groupByRemoteIPs.Count}]");

            // Pre-fetch all IP data in batch to reduce database calls
            var ipAddresses = groupByRemoteIPs.Select(ip => ip.RemoteAddress).ToHashSet();
            var ipDataCache = new Dictionary<string, AbuseIPDB_CheckedIP?>(ipAddresses.Count);
            
            // Batch fetch IP data to minimize database round trips
            foreach (var ipAddress in ipAddresses)
            {
                ipDataCache[ipAddress] = await consoleManager.GetAbuseIPDB_CheckedIPAsync(ipAddress);
            }

            // Process IP statistics efficiently
            const string emptyCountrySpaces = "                                                    "; // 52 spaces pre-allocated
            foreach (var ip in groupByRemoteIPs)
            {
                var ipDB = ipDataCache[ip.RemoteAddress];
                var countryDisplay = ipDB?.CountryName?.PadRight(52, ' ') ?? emptyCountrySpaces;

                statisticsResult.AppendLine($"\tCountry: {countryDisplay}\tIP: {ip.RemoteAddress,-15}\tHits: {ip.Count:N0}x\tlast seen {ip.LastConnectTime.CalculateLastSeen()}");

                // Check if we're approaching output size limit and need to truncate
                if (statisticsResult.Length > 70000)
                {
                    statisticsResult.AppendLine("\t... (output truncated)");
                    break;
                }
            }

            // Group by local ports efficiently  
            var groupByLocalPorts = connections
                .GroupBy(stat => stat.LocalPort)
                .Select(group => new { 
                    LocalPort = group.Key, 
                    Count = group.Count(), 
                    LastConnectTime = group.Max(stat => stat.ConnectionTime) 
                })
                .OrderByDescending(group => group.Count)
                .ToList(); // Materialize to avoid multiple enumeration

            statisticsResult.AppendLine();
            statisticsResult.AppendLine($"Hits by Unique Ports [{groupByLocalPorts.Count}]");

            foreach (var port in groupByLocalPorts)
            {
                // Check output size before adding more content
                if (statisticsResult.Length > 70000)
                {
                    statisticsResult.AppendLine("\t... (port listing truncated)");
                    break;
                }

                statisticsResult.AppendLine($"\tPort: {port.LocalPort.ToString().PadRight(3, ' ')} hit {port.Count:N0}x last hit {port.LastConnectTime.CalculateLastSeen()} ago");
            }

            // Return result efficiently without unnecessary string operations
            var result = statisticsResult.ToString();

            // Apply final length limit if needed
            if (result.Length > 70000)
            {
                var lines = result.Split(Environment.NewLine, StringSplitOptions.None);
                if (lines.Length > 800)
                {
                    return string.Join(Environment.NewLine, lines.Take(800)) + Environment.NewLine + "... (output truncated)";
                }
            }

            return result;
        }

        private static void AppendActiveConnections(StringBuilder statisticsResult, ReverseProxy reverseProxy)
        {
            var activeConnections = reverseProxy.ActiveConnections;
            statisticsResult.AppendLine($"Active connections: {activeConnections.Count()}");
            
            foreach (var activeConnection in activeConnections)
            {
                var cleanedConnectionInfo = $"[{activeConnection.SessionId}] {ProxyHelper.GetConnectionInfo(activeConnection)}";
                statisticsResult.AppendLine($"\t {cleanedConnectionInfo} \t started {activeConnection.ConnectionTime.CalculateLastSeen()} ago");
            }
        }
        internal void DisplayHelp()
        {
            Console.WriteLine("Help Menu");
            Console.WriteLine("-------------------------------------------------");
            Console.WriteLine("Ctrl+C           : Shutdown server");
            Console.WriteLine("H                : Display this help menu");
            Console.WriteLine("D                : Change log level");
            Console.WriteLine("X                : Cross-reference connection history with AbuseIPDB");
            Console.WriteLine("Z                : Check specific IP address with AbuseIPDB");
            Console.WriteLine("S                : Display connection statistics");
            Console.WriteLine("A                : Display active connections");
            Console.WriteLine("-------------------------------------------------");
            Console.WriteLine(Environment.NewLine);
        }
        internal string GetActiveConnections(ReverseProxy reverseProxy)
        {
            var activeConnections = reverseProxy.ActiveConnections.ToList(); // Materialize once
            var statisticsResult = new StringBuilder(256 + (activeConnections.Count * 80)); // Pre-allocate capacity
            
            statisticsResult.AppendLine($"Active connections: {activeConnections.Count}");
            foreach (var activeConnection in activeConnections)
            {
                var cleanedConnectionInfo = $"[{activeConnection.SessionId}] {ProxyHelper.GetConnectionInfo(activeConnection)}";
                statisticsResult.AppendLine($"\t {cleanedConnectionInfo} \t started {activeConnection.ConnectionTime.CalculateLastSeen()} ago");
            }
            return statisticsResult.ToString();
        }
        internal async IAsyncEnumerable<string> GetAbuseIPDBCrossReference(IConsoleManager consoleManager, Instance instance, bool verbose = true, int days = 1)
        {
            using AbuseIPDBClient abuseIPDBClient = new("346ec4585ffe5c587c34760fe79e3f4b4b3ddb7ba3376592e7cb26d6ffa44422c92e096bde8ea64f");
            yield return Environment.NewLine;
            yield return $"{Environment.NewLine}Cross referencing remote IPs with AbuseIPDB service{Environment.NewLine}";

            string result = "";
            var connections = await consoleManager.GetConnections(instance.InstanceId);
            var topRemoteIPs = connections.GroupBy(stat => stat.RemoteAddress)
                                                                  .Select(group => new { group.Key, Count = group.Count() })
                                                                  .OrderByDescending(group => group.Count)
                                                                  .Take(100);

            foreach (var remoteIP in topRemoteIPs.ToList())
            {
                try
                {
                    CheckedIP checkedIP = await abuseIPDBClient.CheckIP(remoteIP.Key, verbose, days);
                    result = FormatAbuseIPDBCheckIP(checkedIP, days, remoteIP.Count);
                }
                catch (Exception ex)
                {
                    result = $"Error when requesting info on IP {remoteIP}. {ex.GetBaseException().Message}";
                }
                yield return result;
            }
        }
        internal string FormatAbuseIPDBCheckIP(CheckedIP checkedip, int days, int localHits)
        {
            return $"IP: {checkedip?.IPAddress?.PadRight(15, ' ')} {(localHits > 0 ? $"Hits: {localHits}" : "")} Confidence: {(checkedip?.AbuseConfidence.ToString() + "%").PadRight(4, ' ')}  Reports [{days} day(s)]: {checkedip?.TotalReports.ToString().PadRight(4, ' ')}  Country: {checkedip?.CountryCode}  Reported: {checkedip?.LastReportedAt.CalculateLastSeen()} ago";
        }
        internal string GetFileVersion()
        {
            var attribute = Assembly.GetExecutingAssembly()
                                    .GetCustomAttribute<AssemblyFileVersionAttribute>();
            return attribute != null ? attribute.Version : "File Version not found";
        }
        internal void LoadSplashScreen()
        {
            //Get max between current and desired window size
            int windowWidth = Math.Max(100, Console.WindowWidth);
            int windowHeight = Math.Max(40, Console.WindowHeight);

            // Ensure the buffer is big enough for the window size
            int bufferWidth = Math.Max(Console.BufferWidth, windowWidth);
            int bufferHeight = Math.Max(Console.BufferHeight, windowHeight);

            // Set window size first if making the buffer smaller
            if (Console.BufferWidth >= bufferWidth && Console.BufferHeight >= bufferHeight)
            {
                Console.SetWindowSize(windowWidth, windowHeight);
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    Console.SetBufferSize(bufferWidth, bufferHeight);
            }
            else
            {
                // Increase buffer size before setting window size to avoid errors
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    Console.SetBufferSize(bufferWidth, bufferHeight);
                Console.SetWindowSize(windowWidth, windowHeight);
            }

            // Now, it's safe to reposition the window if needed
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                Console.SetWindowPosition(0, 0); // Move window to top-left corner

            string[] lines = [
            @"   _   _ _____ _____   ____                                ____                      ",
            @"  | \ | | ____|_   _| |  _ \ _____   _____ _ __ ___  ___  |  _ \ _ __ _____  ___   _ ",
            @"  |  \| |  _|   | |   | |_) / _ \ \ / / _ | '__/ __|/ _ \ | |_) | '__/ _ \ \/ | | | |",
            @" _| |\  | |___  | |   |  _ |  __/\ V |  __| |  \__ |  __/ |  __/| | | (_) >  <| |_| |",
            @"(_|_| \_|_____| |_|   |_| \_\___| \_/ \___|_|  |___/\___| |_|   |_|  \___/_/\_\\__, |",
            @"                                                                                |___/"];

            foreach (string line in lines)
            {
                Console.WriteLine(line);
                _ = Task.Delay(100);
            }
        }
        internal string ReadConsoleValueUntilEnter()
        {
            ConsoleKeyInfo keyInfo;
            string data = "";
            do
            {
                keyInfo = Console.ReadKey();

                //On enter key stop the loop
                if (keyInfo.Key == ConsoleKey.Enter)
                    break;

                //Remove last character from value
                if (keyInfo.Key == ConsoleKey.Backspace)
                {
                    data = data[..^1];

                    //Remove value from console
                    Console.Write(' ');
                    Console.CursorLeft -= 1;
                }
                else //Any other key, accept value
                    data += keyInfo.KeyChar;

            } while (keyInfo.Key != ConsoleKey.Enter);

            //Reset line value in console, by overwriting with empty string
            Console.CursorLeft = 0;
            Console.Write(new string(' ', 100));
            Console.CursorLeft = 0;
            return data;
        }
        internal async Task MoveCursorToPositionWithWaitAsync(int numberOfLines, string waitMessage)
        {
            int cursorBeforeMove = Console.CursorTop;
            int newPosition = Math.Max(0, cursorBeforeMove - numberOfLines);

            Console.SetCursorPosition(0, newPosition);
            Console.Write(new string(' ', Math.Min(100, Console.BufferWidth - 1)));
            Console.SetCursorPosition(0, newPosition);
            Console.Write(waitMessage + "... Press any key to continue ");

            using CancellationTokenSource cancellationTokenSource = new();
            Task cursorTask = ShowWaitCursorAsync(cancellationTokenSource.Token);
            try
            {
                Console.ReadKey(intercept: true);
            }
            finally
            {
                cancellationTokenSource.Cancel();
                try
                {
                    await cursorTask;
                }
                catch (OperationCanceledException) when (cancellationTokenSource.IsCancellationRequested)
                {
                }

                Console.ResetColor();
                Console.SetCursorPosition(0, Math.Min(cursorBeforeMove, Console.BufferHeight - 1));
            }
        }
        private async Task ShowWaitCursorAsync(CancellationToken cancellationToken)
        {
            var cursorSymbols = new[] { '|', '/', '-', '\\' };
            int cursorIndex = 0;
            int cursorLeft = Console.CursorLeft;
            int cursorTop = Console.CursorTop;

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    SetRandomConsoleColor();
                    Console.SetCursorPosition(cursorLeft, cursorTop);
                    Console.Write(cursorSymbols[cursorIndex]);
                    Console.SetCursorPosition(cursorLeft, cursorTop);
                    await Task.Delay(100, cancellationToken);
                    cursorIndex = (cursorIndex + 1) % cursorSymbols.Length;
                }
            }
            finally
            {
                Console.ResetColor();
                Console.SetCursorPosition(cursorLeft, cursorTop);
                Console.Write(' ');
            }
        }
        private void SetRandomConsoleColor()
        {
            var consoleColors = Enum.GetValues(typeof(ConsoleColor)).Cast<ConsoleColor>().Where(c => c != Console.BackgroundColor).ToArray();
            Random random = new();
            int randomIndex = random.Next(consoleColors.Length);
            Console.ForegroundColor = (ConsoleColor)(consoleColors.GetValue(randomIndex) ?? ConsoleColor.Red);
        }
    }
}
