#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace UsbDriverManager
{
    public class DriverSnapshot
    {
        public string SnapshotTime { get; set; } = "";
        public string InstanceId { get; set; } = "";
        public string OriginalServiceName { get; set; } = "";
        public string OriginalInfPath { get; set; } = "";
        public string FilePath { get; set; } = "";

        private static readonly string SnapshotRoot = Path.Combine(AppContext.BaseDirectory, "snapshot");

        static DriverSnapshot()
        {
            if (!Directory.Exists(SnapshotRoot)) Directory.CreateDirectory(SnapshotRoot);
        }

        /// <summary>保存快照（同名驱动直接覆盖，实现同一设备同一驱动只留一份记录）</summary>
        public static void SaveSnapshot(UsbDeviceInfo dev, string infPath)
        {
            var snap = new DriverSnapshot
            {
                InstanceId = dev.InstanceId,
                OriginalServiceName = string.IsNullOrWhiteSpace(dev.CurrentDriverName) ? "未安装驱动" : dev.CurrentDriverName,
                OriginalInfPath = infPath,
                SnapshotTime = DateTime.Now.ToString("yyyyMMdd_HHmmss")
            };

            string safeId = MakeSafeFileName(dev.InstanceId);
            string safeDriverName = MakeSafeFileName(snap.OriginalServiceName);

            // 【核心修改】命名格式：snap_设备实例ID_驱动名.json，保证同一个驱动永远只有一份
            string fileName = $"snap_{safeId}_{safeDriverName}.json";
            string fullPath = Path.Combine(SnapshotRoot, fileName);

            snap.FilePath = fullPath;

            var jsonOpt = new JsonSerializerOptions { WriteIndented = true, IgnoreReadOnlyProperties = true };
            // 覆盖写入
            File.WriteAllText(fullPath, JsonSerializer.Serialize(snap, jsonOpt));
        }

        /// <summary>获取某设备的所有历史快照，按时间倒序</summary>
        public static List<DriverSnapshot> GetAllSnapshots(string instanceId)
        {
            var result = new List<DriverSnapshot>();
            string safeId = MakeSafeFileName(instanceId);

            var files = Directory.GetFiles(SnapshotRoot, $"snap_{safeId}_*.json");
            foreach (var file in files)
            {
                try
                {
                    var json = File.ReadAllText(file);
                    var snap = JsonSerializer.Deserialize<DriverSnapshot>(json);
                    if (snap != null)
                    {
                        // 格式化时间显示
                        snap.SnapshotTime = DateTime.ParseExact(snap.SnapshotTime, "yyyyMMdd_HHmmss", null).ToString("yyyy-MM-dd HH:mm:ss");
                        snap.FilePath = file;
                        result.Add(snap);
                    }
                }
                catch { }
            }
            return result.OrderByDescending(x => x.SnapshotTime).ToList();
        }

        public static bool DeleteSpecificSnapshot(DriverSnapshot snap)
        {
            if (snap == null || string.IsNullOrEmpty(snap.FilePath)) return false;
            try
            {
                if (File.Exists(snap.FilePath))
                {
                    File.Delete(snap.FilePath);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static string MakeSafeFileName(string input)
        {
            return string.Concat(input.Split(Path.GetInvalidFileNameChars()));
        }
    }
}