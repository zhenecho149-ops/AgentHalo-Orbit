// Recovered from the final Orbit build with ILSpy. See NOTICE.md.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;

namespace JarvisHalo
{
	public static class Link
	{
		private static volatile bool lost;

		private static int misses;

		private static long nextCheck;

		private static bool sawRemote;

		private static bool seenConnected;

		public static int Mode(int presence, bool paused, bool preview)
		{
			if (paused || preview)
			{
				return 0;
			}
			if (presence != 0)
			{
				return 2;
			}
			return 1;
		}

		public static bool Red(int mode)
		{
			switch (mode)
			{
			case 2:
				return lost;
			default:
				return false;
			case 1:
				return true;
			}
		}

		private static void Update(bool? online)
		{
			if (!online.HasValue)
			{
				misses = 0;
				lost = false;
				return;
			}
			if (online.Value)
			{
				misses = 0;
				lost = false;
				return;
			}
			if (misses < 3)
			{
				misses++;
			}
			lost = misses >= 3;
		}

		public static void Observe(Dictionary<int, DateTime> roots)
		{
			try
			{
				long timestamp = Stopwatch.GetTimestamp();
				if (timestamp < nextCheck)
				{
					return;
				}
				nextCheck = timestamp + Stopwatch.Frequency * 13 / 10;
				if (!NetworkInterface.GetIsNetworkAvailable())
				{
					Update(false);
					return;
				}
				bool? flag = InternetPresent();
				if (flag == true)
				{
					seenConnected = true;
				}
				if (seenConnected && flag == false)
				{
					Update(false);
					return;
				}
				if (roots.Count > 0)
				{
					sawRemote = true;
					bool? flag2 = Established(2, 24, 0, 20, roots);
					if (flag2 == true)
					{
						Update(true);
						return;
					}
					bool? flag3 = Established(23, 56, 48, 52, roots);
					bool? online;
					if (flag3 != true)
					{
						bool? flag4 = flag2;
						online = ((flag4 != true && flag4.HasValue && flag3 == false) ? new bool?(false) : ((bool?)null));
					}
					else
					{
						online = true;
					}
					Update(online);
					return;
				}
				if (sawRemote)
				{
					Process[] processesByName = Process.GetProcessesByName("ChatGPT");
					try
					{
						if (processesByName.Length != 0)
						{
							Update(false);
							return;
						}
						sawRemote = false;
					}
					finally
					{
						Process[] array = processesByName;
						foreach (Process process in array)
						{
							process.Dispose();
						}
					}
				}
				Update(flag);
			}
			catch (Exception)
			{
				Update(null);
			}
		}

		private static bool? InternetPresent()
		{
			object obj = null;
			try
			{
				Type typeFromCLSID = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));
				obj = Activator.CreateInstance(typeFromCLSID);
				return (bool)typeFromCLSID.InvokeMember("IsConnectedToInternet", BindingFlags.GetProperty, null, obj, null);
			}
			catch (Exception)
			{
				return null;
			}
			finally
			{
				if (obj != null && Marshal.IsComObject(obj))
				{
					Marshal.ReleaseComObject(obj);
				}
			}
		}

		[DllImport("iphlpapi.dll", ExactSpelling = true)]
		private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, int reserved);

		private static bool? Established(int family, int rowSize, int stateOffset, int pidOffset, Dictionary<int, DateTime> roots)
		{
			int size = 0;
			switch (GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, 4, 0))
			{
			case 50u:
				return false;
			case 122u:
				if (size >= 4 && size <= 16777216)
				{
					size += 32 * rowSize;
					IntPtr intPtr = Marshal.AllocHGlobal(size);
					try
					{
						if (GetExtendedTcpTable(intPtr, ref size, false, family, 4, 0) != 0)
						{
							return null;
						}
						int num = Marshal.ReadInt32(intPtr);
						if (num < 0 || num > (size - 4) / rowSize)
						{
							return null;
						}
						for (int i = 0; i < num; i++)
						{
							int num2 = 4 + i * rowSize;
							if (Marshal.ReadInt32(intPtr, num2 + stateOffset) == 5 && roots.ContainsKey(Marshal.ReadInt32(intPtr, num2 + pidOffset)))
							{
								return true;
							}
						}
						return false;
					}
					finally
					{
						Marshal.FreeHGlobal(intPtr);
					}
				}
				goto default;
			default:
				return null;
			}
		}
	}
}
