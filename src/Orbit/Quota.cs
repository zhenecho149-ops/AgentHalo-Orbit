// Recovered from the final Orbit build with ILSpy. See NOTICE.md.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CodexHalo;

namespace JarvisHalo
{
	public static class Quota
	{
		private sealed class Entry
		{
			internal DateTime Stamp;

			internal UsageMetrics Metrics = new UsageMetrics
			{
				ContextInputTokens = -1L
			};
		}

		private struct Track
		{
			internal double Start;

			internal double Length;

			internal Track(PathGeometry geometry, Point center, double cap)
			{
				PathFigure pathFigure = geometry.Figures[0];
				Point startPoint = pathFigure.StartPoint;
				Point point = ((ArcSegment)pathFigure.Segments[0]).Point;
				double num = Math.Atan2(startPoint.Y - center.Y, startPoint.X - center.X);
				Start = num - cap;
				Length = Wrap(Math.Atan2(point.Y - center.Y, point.X - center.X) - num) + 2.0 * cap;
			}
		}

		private const double Tau = Math.PI * 2.0;

		private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

		private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

		private static readonly string Sessions = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex", "sessions");

		private static volatile Entry latest;

		private static DateTime next;

		private static int busy;

		private static object Get(Dictionary<string, object> data, string key)
		{
			object value;
			if (data == null || !data.TryGetValue(key, out value))
			{
				return null;
			}
			return value;
		}

		private static Dictionary<string, object> Child(Dictionary<string, object> data, string key)
		{
			return Get(data, key) as Dictionary<string, object>;
		}

		private static double Number(Dictionary<string, object> data, string key)
		{
			object obj = Get(data, key);
			if (!(obj is int) && !(obj is long) && !(obj is decimal) && !(obj is double))
			{
				return double.NaN;
			}
			return Convert.ToDouble(obj, Inv);
		}

		private static void Window(UsageMetrics m, Dictionary<string, object> window, DateTime now)
		{
			double num = Number(window, "window_minutes");
			double num2 = Number(window, "used_percent");
			double num3 = Number(window, "resets_at");
			if (!(num3 > 0.0) || !(num3 < 253402300799.0) || !(num2 >= 0.0) || !(num2 <= 100.0))
			{
				return;
			}
			DateTime dateTime = Epoch.AddSeconds(num3);
			if (!(dateTime <= now))
			{
				if (num == 10080.0)
				{
					m.HasWeekly = true;
					m.WeeklyUsedPercent = num2;
					m.WeeklyResetUtc = dateTime;
				}
				else if (num == 300.0)
				{
					m.HasFiveHour = true;
					m.FiveHourUsedPercent = num2;
					m.FiveHourResetUtc = dateTime;
				}
			}
		}

		private static Entry Parse(string line, DateTime now)
		{
			if (line.Length > 65536 || line.IndexOf("\"rate_limits\"", StringComparison.Ordinal) < 0 || line.IndexOf("\"token_count\"", StringComparison.Ordinal) < 0)
			{
				return null;
			}
			JavaScriptSerializer javaScriptSerializer = new JavaScriptSerializer();
			javaScriptSerializer.MaxJsonLength = 65536;
			javaScriptSerializer.RecursionLimit = 24;
			Dictionary<string, object> data = javaScriptSerializer.DeserializeObject(line) as Dictionary<string, object>;
			Dictionary<string, object> data2 = Child(data, "payload");
			if (Get(data, "type") as string != "event_msg" || Get(data2, "type") as string != "token_count")
			{
				return null;
			}
			Dictionary<string, object> dictionary = Child(data2, "rate_limits");
			if (dictionary == null || Get(dictionary, "limit_id") as string != "codex")
			{
				return null;
			}
			DateTime result;
			if (!DateTime.TryParse(Get(data, "timestamp") as string, Inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out result) || result > now.AddMinutes(2.0) || result < now.AddDays(-1.0))
			{
				return null;
			}
			Entry entry = new Entry();
			entry.Stamp = result;
			Entry entry2 = entry;
			Window(entry2.Metrics, Child(dictionary, "primary"), now);
			Window(entry2.Metrics, Child(dictionary, "secondary"), now);
			Dictionary<string, object> data3 = Child(data2, "info");
			double num = Number(Child(data3, "last_token_usage"), "input_tokens");
			double num2 = Number(data3, "model_context_window");
			if (num >= 0.0 && num2 > 0.0 && num <= 9.223372036854776E+18 && num2 <= 9.223372036854776E+18)
			{
				entry2.Metrics.ContextInputTokens = (long)num;
				entry2.Metrics.ContextWindowTokens = (long)num2;
			}
			return entry2;
		}

		private static Entry Tail(string path, DateTime now)
		{
			using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
			{
				long num = (fileStream.Position = Math.Max(0L, fileStream.Length - 524288));
				byte[] array = new byte[(int)Math.Min(524288L, fileStream.Length - num)];
				int i;
				int num3;
				for (i = 0; i < array.Length; i += num3)
				{
					num3 = fileStream.Read(array, i, array.Length - i);
					if (num3 <= 0)
					{
						break;
					}
				}
				int num4 = i;
				for (int num5 = i - 1; num5 >= -1; num5--)
				{
					if (num5 < 0 || array[num5] == 10)
					{
						int num6 = num4 - num5 - 1;
						if ((num5 >= 0 || num == 0) && num6 > 40 && num6 < 65536)
						{
							try
							{
								Entry entry = Parse(Encoding.UTF8.GetString(array, num5 + 1, num6), now);
								if (entry != null)
								{
									return entry;
								}
							}
							catch (ArgumentException)
							{
							}
							catch (InvalidOperationException)
							{
							}
							catch (FormatException)
							{
							}
						}
						num4 = num5;
					}
				}
			}
			return null;
		}

		public static void Refresh()
		{
			DateTime now = DateTime.UtcNow;
			if (now < next || Interlocked.Exchange(ref busy, 1) != 0)
			{
				return;
			}
			next = now.AddSeconds(5.0);
			try
			{
				if (!Directory.Exists(Sessions))
				{
					latest = null;
					return;
				}
				Entry entry = null;
				IEnumerable<FileInfo> enumerable = (from f in new DirectoryInfo(Sessions).EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories)
					where (f.Attributes & FileAttributes.ReparsePoint) == 0 && f.LastWriteTimeUtc >= now.AddDays(-1.0)
					orderby f.LastWriteTimeUtc descending
					select f).Take(6);
				foreach (FileInfo item in enumerable)
				{
					if (entry != null && item.LastWriteTimeUtc < entry.Stamp.AddSeconds(-2.0))
					{
						break;
					}
					try
					{
						Entry entry2 = Tail(item.FullName, now);
						if (entry2 != null && (entry == null || entry2.Stamp > entry.Stamp))
						{
							entry = entry2;
						}
					}
					catch (IOException)
					{
					}
					catch (UnauthorizedAccessException)
					{
					}
				}
				if (entry != null && (latest == null || entry.Stamp >= latest.Stamp))
				{
					latest = entry;
				}
			}
			catch (Exception)
			{
			}
			finally
			{
				Interlocked.Exchange(ref busy, 0);
			}
		}

		private static bool Week(Entry e, DateTime now)
		{
			if (e != null && e.Stamp >= now.AddDays(-1.0) && e.Metrics.HasWeekly)
			{
				return e.Metrics.WeeklyResetUtc > now;
			}
			return false;
		}

		private static bool Short(Entry e, DateTime now)
		{
			if (e != null && e.Stamp >= now.AddDays(-1.0) && e.Metrics.HasFiveHour)
			{
				return e.Metrics.FiveHourResetUtc > now;
			}
			return false;
		}

		public static object Snapshot()
		{
			DateTime utcNow = DateTime.UtcNow;
			Entry entry = latest;
			if (entry == null || entry.Stamp < utcNow.AddDays(-1.0))
			{
				return null;
			}
			UsageMetrics metrics = entry.Metrics;
			UsageMetrics usageMetrics = new UsageMetrics();
			usageMetrics.HasFiveHour = Short(entry, utcNow);
			usageMetrics.FiveHourUsedPercent = metrics.FiveHourUsedPercent;
			usageMetrics.FiveHourResetUtc = metrics.FiveHourResetUtc;
			usageMetrics.HasWeekly = Week(entry, utcNow);
			usageMetrics.WeeklyUsedPercent = metrics.WeeklyUsedPercent;
			usageMetrics.WeeklyResetUtc = metrics.WeeklyResetUtc;
			usageMetrics.ContextInputTokens = metrics.ContextInputTokens;
			usageMetrics.ContextWindowTokens = metrics.ContextWindowTokens;
			return usageMetrics;
		}

		public static void Layout(object metrics, Grid shortRow, Grid weekRow, TextBlock name, TextBlock shortName)
		{
			UsageMetrics usageMetrics = (UsageMetrics)metrics;
			shortRow.Visibility = ((!usageMetrics.HasFiveHour) ? Visibility.Collapsed : Visibility.Visible);
			weekRow.Visibility = ((!usageMetrics.HasWeekly && usageMetrics.HasFiveHour) ? Visibility.Collapsed : Visibility.Visible);
			weekRow.Margin = new Thickness(0.0, usageMetrics.HasFiveHour ? 8 : 0, 0.0, 0.0);
			name.Text = "周额度";
			shortName.Text = "5 小时";
			Entry entry = latest;
			string toolTip = (string)(weekRow.ToolTip = ((entry == null) ? "等待 Codex 更新额度" : ("本机记录  " + entry.Stamp.ToLocalTime().ToString("MM-dd HH:mm:ss", Inv))));
			shortRow.ToolTip = toolTip;
		}

		private static double Remaining(DateTime now)
		{
			Entry entry = latest;
			bool flag = Week(entry, now);
			bool flag2 = Short(entry, now);
			if (!flag && !flag2)
			{
				return -1.0;
			}
			double num = Math.Max(flag ? entry.Metrics.WeeklyUsedPercent : 0.0, flag2 ? entry.Metrics.FiveHourUsedPercent : 0.0);
			return Math.Max(0.0, Math.Min(1.0, (100.0 - num) / 100.0));
		}

		private static double Wrap(double angle)
		{
			return angle - Math.Floor(angle / (Math.PI * 2.0)) * (Math.PI * 2.0);
		}

		private static Point Polar(Point center, double radius, double angle)
		{
			return new Point(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
		}

		private static void Arc(StreamGeometryContext ctx, Point tip, double radius, bool large, SweepDirection direction)
		{
			ctx.ArcTo(tip, new Size(radius, radius), 0.0, large, direction, true, true);
		}

		private static void Slot(StreamGeometryContext ctx, Point c, double r, double bore, double cap, Track track, double from, double to)
		{
			double num = track.Start + Math.Max(0.0, from);
			double num2 = track.Start + Math.Min(track.Length, to);
			if (!(num2 - num < 0.001))
			{
				if (num2 - num <= 2.0 * cap + 1E-05)
				{
					Point point = Polar(c, r, (num + num2) * 0.5);
					double num3 = Math.Min(bore, r * Math.Sin((num2 - num) * 0.5));
					Point point2 = new Point(point.X - num3, point.Y);
					Point tip = new Point(point.X + num3, point.Y);
					ctx.BeginFigure(point2, true, true);
					Arc(ctx, tip, num3, false, SweepDirection.Clockwise);
					Arc(ctx, point2, num3, false, SweepDirection.Clockwise);
				}
				else
				{
					num += cap;
					num2 -= cap;
					bool large = num2 - num > Math.PI;
					Point point3 = Polar(c, r + bore, num);
					ctx.BeginFigure(point3, true, true);
					Arc(ctx, Polar(c, r + bore, num2), r + bore, large, SweepDirection.Clockwise);
					Arc(ctx, Polar(c, r - bore, num2), bore, false, SweepDirection.Clockwise);
					Arc(ctx, Polar(c, r - bore, num), r - bore, large, SweepDirection.Counterclockwise);
					Arc(ctx, point3, bore, false, SweepDirection.Clockwise);
				}
			}
		}

		public static bool Begin(DrawingContext dc, Point center, int mode, double radius, double width, PathGeometry[] arcs)
		{
			if (mode == 0)
			{
				return false;
			}
			double num = Remaining(DateTime.UtcNow);
			if (num < 0.0 || num >= 1.0 || arcs.Length != 2)
			{
				return false;
			}
			double num2 = (width + 1.15) * 0.5 - 1.85;
			double cap = Math.Asin(num2 / radius);
			Track track = new Track(arcs[0], center, cap);
			Track track2 = new Track(arcs[1], center, cap);
			double num3 = track.Length + track2.Length;
			double num4 = num * num3;
			StreamGeometry streamGeometry = new StreamGeometry();
			streamGeometry.FillRule = FillRule.EvenOdd;
			StreamGeometry streamGeometry2 = streamGeometry;
			using (StreamGeometryContext streamGeometryContext = streamGeometry2.Open())
			{
				streamGeometryContext.BeginFigure(new Point(center.X - 64.0, center.Y - 64.0), true, true);
				streamGeometryContext.LineTo(new Point(center.X + 64.0, center.Y - 64.0), false, false);
				streamGeometryContext.LineTo(new Point(center.X + 64.0, center.Y + 64.0), false, false);
				streamGeometryContext.LineTo(new Point(center.X - 64.0, center.Y + 64.0), false, false);
				if (num4 < track.Length)
				{
					Slot(streamGeometryContext, center, radius, num2, cap, track, num4, track.Length);
				}
				Slot(streamGeometryContext, center, radius, num2, cap, track2, num4 - track.Length, track2.Length);
			}
			streamGeometry2.Freeze();
			Rect rect = new Rect(center.X - 64.0, center.Y - 64.0, 128.0, 128.0);
			DrawingBrush drawingBrush = new DrawingBrush(new GeometryDrawing(Brushes.White, null, streamGeometry2));
			drawingBrush.Viewbox = rect;
			drawingBrush.Viewport = rect;
			drawingBrush.ViewboxUnits = BrushMappingMode.Absolute;
			drawingBrush.ViewportUnits = BrushMappingMode.Absolute;
			DrawingBrush drawingBrush2 = drawingBrush;
			drawingBrush2.Freeze();
			dc.PushOpacityMask(drawingBrush2);
			return true;
		}
	}
}
