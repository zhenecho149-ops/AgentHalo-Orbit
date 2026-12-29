// Recovered from the final Orbit build with ILSpy. See NOTICE.md.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using CodexHalo;

namespace JarvisHalo
{
	public static class DesktopReviews
	{
		private sealed class Ticket
		{
			public DateTime Opened;

			public DateTime Closed;

			public string Thread = "";
		}

		private sealed class Tail
		{
			public string Run;

			public string FileName;

			public long Offset;

			public string Part = "";

			public bool Skip;

			public void Read()
			{
				using (FileStream fileStream = new FileStream(FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
				{
					if (fileStream.Length < Offset)
					{
						Offset = 0L;
						Part = "";
						Skip = false;
					}
					if (fileStream.Length == Offset)
					{
						return;
					}
					if (fileStream.Length - Offset > 16777216)
					{
						Offset = fileStream.Length - 16777216;
						Part = "";
						Skip = true;
					}
					fileStream.Position = Offset;
					using (StreamReader streamReader = new StreamReader(fileStream, Encoding.UTF8, false, 16384, true))
					{
						char[] array = new char[16384];
						int num;
						while ((num = streamReader.Read(array, 0, array.Length)) > 0)
						{
							int num2 = 0;
							for (int i = 0; i < num; i++)
							{
								if (array[i] != '\n')
								{
									continue;
								}
								if (!Skip)
								{
									int length = Math.Min(1024 - Part.Length, i - num2);
									string text = Part + new string(array, num2, length);
									if (text.IndexOf("[windows-review-request]", StringComparison.Ordinal) >= 0 || text.IndexOf("[host-app-server-manager] Sending server response", StringComparison.Ordinal) >= 0)
									{
										Consume(Run, text);
									}
								}
								Part = "";
								Skip = false;
								num2 = i + 1;
							}
							if (!Skip && num2 < num && Part.Length < 1024)
							{
								Part += new string(array, num2, Math.Min(num - num2, 1024 - Part.Length));
							}
						}
						Offset = fileStream.Position;
					}
				}
			}
		}

		private static readonly Dictionary<string, Tail> tails = new Dictionary<string, Tail>(StringComparer.OrdinalIgnoreCase);

		private static readonly Dictionary<string, Ticket> tickets = new Dictionary<string, Ticket>();

		private static readonly Dictionary<string, DateTime> ended = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

		private static readonly object gate = new object();

		private static readonly Regex logName = new Regex("^codex-desktop-([a-fA-F0-9-]{36})-(\\d+)-.*\\.log$", RegexOptions.IgnoreCase);

		private static readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData\\Local\\Packages\\OpenAI.Codex_2p2nqsd0c76g0\\LocalCache\\Local\\Codex\\Logs");

		private static DateTime nextDiscover;

		private static DateTime nextRead;

		private static volatile int pending;

		private static string Field(string row, string key)
		{
			string text = " " + key + "=";
			int num = row.IndexOf(text, StringComparison.Ordinal);
			if (num < 0)
			{
				return "";
			}
			num += text.Length;
			int num2 = row.IndexOfAny(new char[4] { ' ', '\r', '\n', '\t' }, num);
			return row.Substring(num, ((num2 < 0) ? row.Length : num2) - num);
		}

		private static void Consume(string run, string line)
		{
			bool flag = line.IndexOf("[electron-message-handler] [windows-review-request] reveal requested ", StringComparison.Ordinal) >= 0;
			bool flag2 = line.IndexOf("[host-app-server-manager] Sending server response ", StringComparison.Ordinal) >= 0;
			if (!flag && !flag2)
			{
				return;
			}
			int num = line.IndexOf(' ');
			DateTime result;
			if (num < 0 || !DateTime.TryParse(line.Substring(0, num), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out result))
			{
				return;
			}
			string text = Field(line, flag ? "requestId" : "id");
			string text2 = Field(line, "method");
			if (flag && Field(line, "hostId") != "local")
			{
				return;
			}
			switch (text)
			{
			case "undefined":
				return;
			case "null":
				return;
			}
			if (text.Length > 128 || text2 == "")
			{
				return;
			}
			if (!(text2 == "mcpServer/elicitation/request") && !text2.EndsWith("/requestApproval", StringComparison.OrdinalIgnoreCase))
			{
				switch (text2)
				{
				default:
					return;
				case "execCommandApproval":
				case "applyPatchApproval":
				case "item/tool/requestUserInput":
				case "item/permissions/requestApproval":
					break;
				}
			}
			string key = run + "|" + text2 + "|" + text;
			Ticket value;
			if (!tickets.TryGetValue(key, out value))
			{
				value = (tickets[key] = new Ticket());
			}
			if (flag && result > value.Opened)
			{
				value.Opened = result;
				value.Thread = Field(line, "conversationId");
			}
			if (flag2 && result > value.Closed)
			{
				value.Closed = result;
			}
		}

		public static void End(string thread, DateTime time)
		{
			if (string.IsNullOrEmpty(thread) || time == DateTime.MinValue)
			{
				return;
			}
			lock (gate)
			{
				DateTime value;
				if (!ended.TryGetValue(thread, out value) || time > value)
				{
					ended[thread] = time;
				}
			}
		}

		private static int CountOpen()
		{
			int num = 0;
			foreach (Ticket value2 in tickets.Values)
			{
				DateTime value;
				if (value2.Opened > value2.Closed && (!ended.TryGetValue(value2.Thread, out value) || value < value2.Opened))
				{
					num++;
				}
			}
			return num;
		}

		private static void Discover(DateTime now)
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			for (int i = 0; i <= 1; i++)
			{
				string path = Path.Combine(root, now.AddDays(-i).ToString("yyyy'/'MM'/'dd", CultureInfo.InvariantCulture));
				if (!Directory.Exists(path))
				{
					continue;
				}
				string[] files = Directory.GetFiles(path, "codex-desktop-*.log");
				foreach (string text in files)
				{
					Match match = logName.Match(Path.GetFileName(text));
					int result;
					if (!match.Success || !int.TryParse(match.Groups[2].Value, out result))
					{
						continue;
					}
					try
					{
						using (Process process = Process.GetProcessById(result))
						{
							if ((!string.Equals(process.ProcessName, "ChatGPT", StringComparison.OrdinalIgnoreCase) && !string.Equals(process.ProcessName, "Codex", StringComparison.OrdinalIgnoreCase)) || File.GetCreationTimeUtc(text) < process.StartTime.ToUniversalTime().AddMinutes(-1.0))
							{
								continue;
							}
							goto IL_0124;
						}
					}
					catch
					{
					}
					continue;
					IL_0124:
					string value = match.Groups[1].Value;
					hashSet2.Add(value);
					hashSet.Add(text);
					if (!tails.ContainsKey(text))
					{
						tails[text] = new Tail
						{
							Run = value,
							FileName = text
						};
					}
				}
			}
			foreach (string item in new List<string>(tails.Keys))
			{
				if (!hashSet.Contains(item))
				{
					tails.Remove(item);
				}
			}
			foreach (string item2 in new List<string>(tickets.Keys))
			{
				if (!hashSet2.Contains(item2.Split('|')[0]))
				{
					tickets.Remove(item2);
				}
			}
		}

		public static bool Poll()
		{
			try
			{
				DateTime utcNow = DateTime.UtcNow;
				lock (gate)
				{
					if (utcNow < nextRead)
					{
						return false;
					}
					nextRead = utcNow.AddMilliseconds(390.0);
					if (utcNow >= nextDiscover)
					{
						nextDiscover = utcNow.AddSeconds(4.0);
						Discover(utcNow);
					}
					foreach (Tail value in tails.Values)
					{
						try
						{
							value.Read();
						}
						catch (IOException)
						{
						}
						catch (UnauthorizedAccessException)
						{
						}
					}
					int num = pending;
					pending = CountOpen();
					return num != pending;
				}
			}
			catch
			{
				return false;
			}
		}

		public static void Apply(object aggregate)
		{
			AggregateSnapshot aggregateSnapshot = aggregate as AggregateSnapshot;
			if (aggregateSnapshot != null && pending != 0 && !(aggregateSnapshot.Label == "PAUSED"))
			{
				aggregateSnapshot.State = HaloState.Attention;
				aggregateSnapshot.Label = "等你审批";
				aggregateSnapshot.Detail = "Codex · 待确认";
				aggregateSnapshot.Presence = AgentPresenceState.Active;
				aggregateSnapshot.TurnPhase = AgentTurnPhase.AwaitingUser;
				aggregateSnapshot.Activity = AgentActivityKind.None;
				aggregateSnapshot.AnswerStreaming = false;
				aggregateSnapshot.AttentionReason = AgentAttentionReason.Approval;
				aggregateSnapshot.EvidenceKind = "desktop_review";
			}
		}
	}
}
