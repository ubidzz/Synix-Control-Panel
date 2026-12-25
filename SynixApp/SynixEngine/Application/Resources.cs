// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.MonitoringHandler;

namespace Synix_Control_Panel.SynixEngine
{
	public partial class Core
	{

		private static double? _cachedPhysicalRamGb = null;

		private void UpdateResourceStats()
		{

			var usage = ResourceMonitor.GetTotalResources(ServerRegistry.Servers);

			TotalCpuUsage = usage.TotalCpuPercent;
			TotalRamUsageGb = usage.TotalRamMB / 1024.0;

			if (_cachedPhysicalRamGb == null)
			{

				_cachedPhysicalRamGb = ResourceMonitor.GetTotalSystemRamMB() / 1024.0;
			}

			TotalRamGb = _cachedPhysicalRamGb.Value - 5.0;

			if (TotalRamGb < 1) TotalRamGb = _cachedPhysicalRamGb.Value;
		}
	}
}
