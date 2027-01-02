using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using AgOpenGPS.Core.Models;

namespace AgOpenGPS.IO
{
    public static class RecPathFiles
    {
        /// <summary>The plan of RecPath.txt with the same passes in the same order, begun at the other end of the first one.</summary>
        public const string OtherStart = "RecPathOtherStart.txt";

        public static List<CRecPathPt> Load(string fieldDirectory, string fileName = "RecPath.txt")
        {
            var list = new List<CRecPathPt>();
            var path = Path.Combine(fieldDirectory, fileName);
            if (!File.Exists(path)) return list;

            using (var reader = new StreamReader(path))
                return Read(reader);
        }

        /// <summary>Reads a path from the text of a RecPath.txt.</summary>
        public static List<CRecPathPt> Read(TextReader reader)
        {
            var list = new List<CRecPathPt>();
            string headerOrCount = reader.ReadLine();
            string cntLine = reader.ReadLine();
            int numPoints;

            if (cntLine == null && headerOrCount != null && int.TryParse(headerOrCount.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out numPoints))
            {
                // single-line count
            }
            else
            {
                if (cntLine == null || !int.TryParse(cntLine.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out numPoints))
                    return list;
            }

            for (int i = 0; i < numPoints && reader.Peek() >= 0; i++)
            {
                var words = (reader.ReadLine() ?? string.Empty).Split(',');
                if (words.Length < 5) continue;

                var pt = new CRecPathPt(
                    double.Parse(words[0], CultureInfo.InvariantCulture), // easting
                    double.Parse(words[1], CultureInfo.InvariantCulture), // northing
                    double.Parse(words[2], CultureInfo.InvariantCulture), // heading
                    double.Parse(words[3], CultureInfo.InvariantCulture), // speed
                    bool.Parse(words[4]));
                ReadPart(words, pt);
                list.Add(pt);
            }

            return list;
        }

        /// <summary>Two more values where only a part of the implement works: its left and right edge, in metres from the middle.</summary>
        public static void ReadPart(string[] words, CRecPathPt pt)
        {
            if (words.Length < 7
                || !double.TryParse(words[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double left)
                || !double.TryParse(words[6], NumberStyles.Float, CultureInfo.InvariantCulture, out double right)
                || left >= right) return;
            pt.WorkLeft = left;
            pt.WorkRight = right;
        }

        public static void Save(string fieldDirectory, IReadOnlyList<CRecPathPt> recList, string fileName = "RecPath.txt")
        {
            var filename = Path.Combine(fieldDirectory, fileName ?? "RecPath.txt");

            FileIoUtils.SaveSafely(filename, writer =>
            {
                writer.WriteLine("$RecPath");
                var list = recList ?? new List<CRecPathPt>();

                writer.WriteLine(list.Count.ToString(CultureInfo.InvariantCulture));
                for (int i = 0; i < list.Count; i++)
                {
                    var p = list[i];
                    string part = p.IsPartOfWidth ? $",{FileIoUtils.FormatDouble(p.WorkLeft, 2)},{FileIoUtils.FormatDouble(p.WorkRight, 2)}" : string.Empty;
                    writer.WriteLine($"{FileIoUtils.FormatDouble(p.easting, 3)},{FileIoUtils.FormatDouble(p.northing, 3)},{FileIoUtils.FormatDouble(p.heading, 3)},{FileIoUtils.FormatDouble(p.speed, 1)},{p.autoBtnState}{part}");
                }
            });
        }

        /// <summary>
        /// Create or overwrite an empty RecPath.txt with legacy-compatible header.
        /// </summary>
        public static void CreateEmpty(string fieldDirectory)
        {
            if (string.IsNullOrEmpty(fieldDirectory))
            {
                throw new ArgumentNullException(nameof(fieldDirectory));
            }

            if (!Directory.Exists(fieldDirectory))
            {
                Directory.CreateDirectory(fieldDirectory);
            }

            var path = Path.Combine(fieldDirectory, "RecPath.txt");
            FileIoUtils.SaveSafely(path, writer =>
            {
                writer.WriteLine("$RecPath");
                writer.WriteLine("0");
            });
        }
    }
}
