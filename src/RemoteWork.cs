using JarvisHalo;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Threading;
using System.Windows.Threading;

namespace CodexHalo
{
    // Only count a live command under the desktop's remote exec-server.
    // WMI returns the ID only. No conversation, argv or environment is stored.
    internal sealed class RemoteWork : IDisposable
    {
        private readonly int session = Process.GetCurrentProcess().SessionId;
        private readonly Dictionary<int, DateTime> roots = new Dictionary<int, DateTime>();
        private DateTime nextDiscovery;
        private Timer timer;
        private volatile bool closed;
        private int checking;
        public bool Active { get; private set; }
        internal int ServerCount { get { return roots.Count; } }
        internal void Start(Dispatcher ui, Action refresh)
        {
            bool previous = false;
            timer = new Timer(delegate {
                if (closed || Interlocked.Exchange(ref checking, 1) != 0) return;
                try {
                    bool active = false;
                    try { active = Sample(); }
                    catch (Exception) { roots.Clear(); }
                    if (previous == active || closed || ui.HasShutdownStarted) return;
                    previous = active;
                    ui.BeginInvoke(new Action(delegate {
                        if (closed) return;
                        Active = active;
                        refresh();
                    }));
                } finally { Interlocked.Exchange(ref checking, 0); }
            }, null, 0, 300);
        }
        public void Dispose() { closed = true; if (timer != null) timer.Dispose(); }

        private bool IsRemote(int pid)
        {
            string query = "SELECT ProcessId FROM Win32_Process WHERE ProcessId=" + pid +
                " AND SessionId=" + session + " AND Name='codex.exe'" +
                " AND CommandLine LIKE '% exec-server %' AND CommandLine LIKE '% --remote %'";
            using (ManagementObjectSearcher scan = new ManagementObjectSearcher(query))
            using (ManagementObjectCollection hits = scan.Get())
                return hits.Count == 1;
        }
        internal bool Sample()
        {
            var tree = HostProcessTable.Live(false);
            if (DateTime.UtcNow >= nextDiscovery) {
                nextDiscovery = DateTime.UtcNow.AddSeconds(5);
                var old = new Dictionary<int, DateTime>(roots);
                roots.Clear();
                foreach (var p in tree.Values) {
                    HostProcessRecord parent;
                    DateTime start, cached;
                    if (Named(p, "codex.exe") && tree.TryGetValue(p.ParentProcessId, out parent)
                        && Named(parent, "ChatGPT.exe")
                        && WindowsProcessProbe.TryGetLiveStartTime(p.ProcessId, out start)
                        && ((old.TryGetValue(p.ProcessId, out cached) && cached == start)
                            || IsRemote(p.ProcessId))) roots[p.ProcessId] = start;
                }
            }
            bool active = HasCommand(tree, roots, Live);
            Link.Observe(roots);
            Quota.Refresh();
            return active;
        }
        private static DateTime Live(int id)
        {
            DateTime created;
            return WindowsProcessProbe.TryGetLiveStartTime(id, out created) ? created : DateTime.MinValue;
        }
        private static bool Named(HostProcessRecord p, string name)
        { return String.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase); }

        internal static bool HasCommand(Dictionary<int, HostProcessRecord> tree,
            Dictionary<int, DateTime> servers, Func<int,DateTime> started)
        {
            foreach (var server in servers) {
                HostProcessRecord root;
                if (!tree.TryGetValue(server.Key, out root) || !Named(root, "codex.exe")
                    || started(server.Key) != server.Value) continue;
                foreach (var p in tree.Values) {
                    if (!(Named(p,"pwsh.exe") || Named(p,"powershell.exe") || Named(p,"cmd.exe")
                        || Named(p,"bash.exe") || Named(p,"sh.exe") || Named(p,"wsl.exe")
                        || Named(p,"python.exe") || Named(p,"python3.exe")
                        || Named(p,"codex-command-runner.exe"))) continue;
                    var parent = p.ParentProcessId;
                    var bridge = new List<int>();
                    HostProcessRecord step;
                    while (parent != server.Key && bridge.Count < 3 && tree.TryGetValue(parent, out step)
                        && (Named(step,"codex.exe") || Named(step,"node_repl.exe")
                            || Named(step,"codex-command-runner.exe"))) {
                        bridge.Add(parent);
                        parent = step.ParentProcessId;
                    }
                    if (parent != server.Key) continue;
                    DateTime child = started(p.ProcessId);
                    foreach (int id in bridge) {
                        var when = started(id);
                        if (child < when) { child = DateTime.MinValue; break; }
                        child = when;
                    }
                    if (child >= server.Value) return true;
                }
            }
            return false;
        }

        internal static AggregateSnapshot Merge(AggregateSnapshot local, bool remote)
        {
            if (!remote || local.State == HaloState.Attention || local.State == HaloState.Error
                || local.Label == "PAUSED" || local.TurnPhase == AgentTurnPhase.AwaitingUser) return local;
            bool both = local.State == HaloState.Thinking || local.State == HaloState.Working;
            return new AggregateSnapshot {
                State = HaloState.Working, Label = both ? "本机 + 远程" : "远程执行",
                Detail = both ? "Codex 和远程任务正在工作" : "贾维斯等远程助手正在执行命令",
                Presence = AgentPresenceState.Active, TurnPhase = AgentTurnPhase.Executing,
                Activity = AgentActivityKind.RunningCommand, EvidenceSource = AgentEvidenceSource.Process,
                EvidenceKind = "remote_command", FocusedAgent = local.FocusedAgent, Sessions = local.Sessions
            };
        }
        internal static string Detail(AggregateSnapshot value, string normal)
        {
            return value.EvidenceKind == "remote_command" ? value.Detail : normal;
        }
    }
}
