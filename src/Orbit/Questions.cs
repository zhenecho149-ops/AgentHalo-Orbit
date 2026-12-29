// Recovered from the final Orbit build with ILSpy. See NOTICE.md.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Web.Script.Serialization;
using CodexHalo;

namespace JarvisHalo
{
	public static class Questions
	{
		private sealed class Pending
		{
			public readonly Dictionary<string, bool> Ids = new Dictionary<string, bool>(StringComparer.Ordinal);
		}

		private const string Marker = "jarvis_pending_question";

		private const string Reply = "<send_user_message_question_reply>";

		private static readonly ConditionalWeakTable<SessionSnapshot, Pending> waiting = new ConditionalWeakTable<SessionSnapshot, Pending>();

		private static string Text(Dictionary<string, object> item, string key)
		{
			object value;
			if (item == null || !item.TryGetValue(key, out value))
			{
				return "";
			}
			return (value as string) ?? "";
		}

		private static bool IsName(string name, string suffix)
		{
			if (!(name == suffix) && !name.EndsWith("." + suffix, StringComparison.Ordinal))
			{
				return name.EndsWith("__" + suffix, StringComparison.Ordinal);
			}
			return true;
		}

		private static bool Accepted(string result)
		{
			if (result.Length > 2048)
			{
				return false;
			}
			Dictionary<string, object> dictionary = new JavaScriptSerializer().DeserializeObject(result) as Dictionary<string, object>;
			object value;
			if (dictionary != null && dictionary.TryGetValue("accepted", out value) && value is bool)
			{
				return (bool)value;
			}
			return false;
		}

		private static void Answer(Pending p, string text)
		{
			if (!text.StartsWith("<send_user_message_question_reply>", StringComparison.Ordinal) || text.Length > 1048576)
			{
				return;
			}
			int num = text.IndexOf("</send_user_message_question_reply>", StringComparison.Ordinal);
			string input = ((num < 0) ? text.Substring("<send_user_message_question_reply>".Length) : text.Substring("<send_user_message_question_reply>".Length, num - "<send_user_message_question_reply>".Length)).Trim();
			JavaScriptSerializer javaScriptSerializer = new JavaScriptSerializer();
			object[] array = javaScriptSerializer.DeserializeObject(input) as object[];
			if (array == null)
			{
				return;
			}
			object[] array2 = array;
			foreach (object obj in array2)
			{
				string text2 = Text(obj as Dictionary<string, object>, "questionItemId");
				if (text2.StartsWith("[", StringComparison.Ordinal))
				{
					object[] array3 = javaScriptSerializer.DeserializeObject(text2) as object[];
					if (array3 != null && array3.Length >= 2 && array3[1] is string && IsName((array3[0] as string) ?? "", "request_user_input_async"))
					{
						p.Ids.Remove((string)array3[1]);
					}
				}
			}
		}

		public static void Observe(object snapshot, string kind, Dictionary<string, object> d, DateTime utc)
		{
			try
			{
				SessionSnapshot sessionSnapshot = (SessionSnapshot)snapshot;
				Pending value;
				switch (kind)
				{
				case "task_started":
				case "task_complete":
				case "turn_complete":
				case "turn_aborted":
				case "turn_failed":
				case "task_cancelled":
				case "task_failed":
				case "task_interrupted":
				case "fatal_error":
					DesktopReviews.End(sessionSnapshot.ThreadId, utc);
					waiting.Remove(sessionSnapshot);
					return;
				case "function_call":
				case "custom_tool_call":
				{
					string name = Text(d, "name");
					bool flag = IsName(name, "request_user_input_async");
					if (!flag && !IsName(name, "request_user_input") && !IsName(name, "request_permissions") && !IsName(name, "request_approval"))
					{
						return;
					}
					string text = Text(d, "call_id");
					if (text.Length != 0 && text.Length <= 256)
					{
						value = waiting.GetValue(sessionSnapshot, (SessionSnapshot ignored) => new Pending());
						if (value.Ids.Count < 64)
						{
							value.Ids[text] = flag;
						}
					}
					return;
				}
				}
				if (!waiting.TryGetValue(sessionSnapshot, out value))
				{
					return;
				}
				switch (kind)
				{
				case "function_call_output":
				case "custom_tool_call_output":
				{
					string key = Text(d, "call_id");
					bool value3;
					if (!value.Ids.TryGetValue(key, out value3))
					{
						return;
					}
					bool flag2 = false;
					if (value3)
					{
						try
						{
							flag2 = Accepted(Text(d, "output"));
						}
						catch
						{
						}
					}
					if (!flag2)
					{
						value.Ids.Remove(key);
					}
					break;
				}
				case "message":
					if (Text(d, "role") == "user")
					{
						object value2;
						if (!d.TryGetValue("content", out value2))
						{
							break;
						}
						IEnumerable enumerable = value2 as IEnumerable;
						if (value2 is string)
						{
							Answer(value, (string)value2);
							break;
						}
						if (enumerable == null)
						{
							break;
						}
						foreach (object item in enumerable)
						{
							Answer(value, Text(item as Dictionary<string, object>, "text"));
						}
						break;
					}
					goto default;
				default:
					switch (kind)
					{
					case "user_message":
						Answer(value, Text(d, "message"));
						break;
					case "request_user_input_cancelled":
					case "request_user_input_response":
					case "user_input_response":
						value.Ids.Remove(Text(d, "call_id"));
						break;
					}
					break;
				}
				if (value.Ids.Count == 0)
				{
					waiting.Remove(sessionSnapshot);
				}
			}
			catch (Exception)
			{
			}
		}

		public static void Project(object result, object original)
		{
			SessionSnapshot sessionSnapshot = (SessionSnapshot)result;
			SessionSnapshot sessionSnapshot2 = (SessionSnapshot)original;
			Pending value;
			if (sessionSnapshot2 != null && sessionSnapshot != null && waiting.TryGetValue(sessionSnapshot2, out value) && value.Ids.Count != 0)
			{
				sessionSnapshot.State = HaloState.Attention;
				sessionSnapshot.Active = true;
				sessionSnapshot.TurnPhase = AgentTurnPhase.AwaitingUser;
				sessionSnapshot.Activity = AgentActivityKind.None;
				sessionSnapshot.Action = "等你回复";
				sessionSnapshot.EvidenceKind = "jarvis_pending_question";
				sessionSnapshot.AttentionReason = AgentAttentionReason.UserInput;
			}
		}

		public static bool Confirmed(object item)
		{
			SessionSnapshot sessionSnapshot = item as SessionSnapshot;
			if (sessionSnapshot != null && sessionSnapshot.Active)
			{
				return sessionSnapshot.State == HaloState.Attention;
			}
			return false;
		}

		public static bool AnyConfirmed(IEnumerable list)
		{
			if (list != null)
			{
				foreach (object item in list)
				{
					if (Confirmed(item))
					{
						return true;
					}
				}
			}
			return false;
		}
	}
}
