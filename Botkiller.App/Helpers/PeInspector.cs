using Botkiller.App.Models;
using System;
using System.IO;
using System.Text;

namespace Botkiller.App.Helpers
{
    public sealed class PeInspector
    {
        private const uint SectionExecutable = 0x20000000;
        private const uint SectionWritable = 0x80000000;

        public PeInspectionResult Inspect(string path)
        {
            var result = new PeInspectionResult();

            if (string.IsNullOrWhiteSpace(path) || !PathHelper.SafeFileExists(path))
            {
                result.Anomalies.Add("Datei fehlt.");
                return result;
            }

            try
            {
                using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new BinaryReader(stream, Encoding.ASCII))
                {
                    if (stream.Length < 256)
                    {
                        result.HasHeaderAnomaly = true;
                        result.Anomalies.Add("Datei ist für ein gültiges PE-Image zu klein.");
                        return result;
                    }

                    if (reader.ReadUInt16() != 0x5A4D)
                    {
                        result.HasHeaderAnomaly = true;
                        result.Anomalies.Add("MZ-Signatur fehlt.");
                        return result;
                    }

                    stream.Seek(0x3C, SeekOrigin.Begin);
                    var peOffset = reader.ReadInt32();
                    if (peOffset < 0 || peOffset > stream.Length - 256)
                    {
                        result.HasHeaderAnomaly = true;
                        result.Anomalies.Add("PE-Offset ist unplausibel.");
                        return result;
                    }

                    stream.Seek(peOffset, SeekOrigin.Begin);
                    if (reader.ReadUInt32() != 0x4550)
                    {
                        result.HasHeaderAnomaly = true;
                        result.Anomalies.Add("PE-Signatur fehlt.");
                        return result;
                    }

                    result.IsValidPe = true;
                    reader.ReadUInt16();
                    var sectionCount = reader.ReadUInt16();
                    reader.ReadUInt32();
                    reader.ReadUInt32();
                    reader.ReadUInt32();
                    var optionalHeaderSize = reader.ReadUInt16();
                    reader.ReadUInt16();

                    if (sectionCount == 0 || sectionCount > 96)
                    {
                        result.HasHeaderAnomaly = true;
                        result.Anomalies.Add("Anzahl der Abschnitte ist unplausibel.");
                    }

                    var sectionOffset = peOffset + 4 + 20 + optionalHeaderSize;
                    stream.Seek(sectionOffset, SeekOrigin.Begin);

                    for (var index = 0; index < sectionCount; index++)
                    {
                        var nameBytes = reader.ReadBytes(8);
                        var name = Encoding.ASCII.GetString(nameBytes).TrimEnd('\0');
                        reader.ReadUInt32();
                        reader.ReadUInt32();
                        var rawSize = reader.ReadUInt32();
                        var rawPointer = reader.ReadUInt32();
                        reader.ReadUInt32();
                        reader.ReadUInt32();
                        reader.ReadUInt16();
                        reader.ReadUInt16();
                        var characteristics = reader.ReadUInt32();

                        if (rawPointer + rawSize > stream.Length)
                        {
                            result.HasSizeAnomaly = true;
                            result.Anomalies.Add(string.Format("Abschnitt {0} zeigt über das Dateiende hinaus.", name));
                        }

                        if ((characteristics & SectionExecutable) != 0 && (characteristics & SectionWritable) != 0)
                        {
                            result.HasExecutableWritableSection = true;
                            result.Anomalies.Add(string.Format("Abschnitt {0} ist gleichzeitig ausführbar und schreibbar.", name));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                result.HasHeaderAnomaly = true;
                result.Anomalies.Add("PE-Analyse fehlgeschlagen: " + ex.Message);
            }

            return result;
        }
    }
}
