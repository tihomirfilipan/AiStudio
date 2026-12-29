using Newtonsoft.Json;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AgOpenGPS.IO
{
    /// <summary>A plan of the AutoRouter for one field and one machine, as the page hands it over.</summary>
    public class MachinePlan
    {
        public string Machine;      // tractor and implement profile
        public string Values;       // width, radius ... the plan was made with
        public string Fence;        // of the boundary the plan was made for, see MachinePlanFiles.FenceKey
        public string RecPath;
        public string OtherStart;   // the same plan begun at the other end, null when not worked out yet
        public string Tracks;
        public string Headland;

        [JsonIgnore]
        public string Id => Machine + "|" + Values + "|" + Fence;
    }

    /// <summary>The plans of a field, one file for every machine, in the folder MachinePlans of the field.</summary>
    public static class MachinePlanFiles
    {
        public const string Folder = "MachinePlans";
        private const string ActiveFile = "_active.txt";

        /// <summary>A short key of the boundary: another boundary needs another plan.</summary>
        public static string FenceKey(string fenceText)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(fenceText ?? "")), 0, 12).Replace("-", "");
            }
        }

        private static string PathOf(string fieldDirectory, string machine)
        {
            var name = new StringBuilder(machine);
            foreach (char c in Path.GetInvalidFileNameChars()) name.Replace(c, '_');
            return Path.Combine(fieldDirectory, Folder, name + ".json");
        }

        public static void Save(string fieldDirectory, MachinePlan plan)
        {
            Directory.CreateDirectory(Path.Combine(fieldDirectory, Folder));
            FileIoUtils.SaveSafely(PathOf(fieldDirectory, plan.Machine), w => w.Write(JsonConvert.SerializeObject(plan, Formatting.Indented)));
        }

        /// <summary>The plan of the machine, null when there is none or it was made for another boundary or with other values.</summary>
        public static MachinePlan Load(string fieldDirectory, string machine, string values, string fence)
        {
            string path = PathOf(fieldDirectory, machine);
            if (!File.Exists(path)) return null;
            MachinePlan plan = JsonConvert.DeserializeObject<MachinePlan>(File.ReadAllText(path));
            return plan != null && plan.Machine == machine && plan.Values == values && plan.Fence == fence && !string.IsNullOrEmpty(plan.RecPath) ? plan : null;
        }

        /// <summary>Id of the plan the recorded path of the field was taken from last, null when there was none.</summary>
        public static string LoadActive(string fieldDirectory)
        {
            string path = Path.Combine(fieldDirectory, Folder, ActiveFile);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }

        public static void SaveActive(string fieldDirectory, string id)
        {
            Directory.CreateDirectory(Path.Combine(fieldDirectory, Folder));
            FileIoUtils.SaveSafely(Path.Combine(fieldDirectory, Folder, ActiveFile), w => w.Write(id));
        }

        /// <summary>The plan with this id, whatever machine is in use now.</summary>
        public static MachinePlan LoadById(string fieldDirectory, string id)
        {
            string[] parts = (id ?? "").Split('|');
            return parts.Length == 3 ? Load(fieldDirectory, parts[0], parts[1], parts[2]) : null;
        }
    }
}
