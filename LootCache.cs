using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace TitanToolsDesktopSync {
    internal sealed partial class RecipeCache {
        private static readonly Regex LootStart = new Regex(@"^[ \t]*TitanToolsData[ \t]*=", RegexOptions.Multiline);
        private static readonly Regex LootId = new Regex(@"\A([a-zA-Z0-9-]{1,35})-([1-9][0-9]?|100)\z");
        private static readonly Regex LootItem = new Regex(@"\Aitem:([1-9][0-9]{0,9})(?=[:\-]|\z)[:0-9-]*\z");
        private static readonly Regex LootItemLink = new Regex(@"\|H(item:[^|]+)\|h");
        private static readonly Regex LootBadText = new Regex(@"[\p{Cc}|]");
        private static readonly HashSet<string> LootClasses = new HashSet<string> {
            "DRUID", "HUNTER", "MAGE", "PALADIN", "PRIEST", "ROGUE", "SHAMAN", "WARLOCK", "WARRIOR"
        };
        private static readonly string[] LootTables = { "lootHistory", "lootImportedHistory" };
        private static readonly string[] LootFields = { "id", "item", "winner", "winnerClass", "winnerLabel", "reason", "tradedAt", "started", "host", "hostLabel", "awardedAt", "awardRevision" };

        internal string ExportLoot() {
            Match first = LootStart.Match(source);
            if(!first.Success) return null;
            var data = new Parser(source,first.Index+first.Length).ReadTable(0,new HashSet<string>(LootTables));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var rows = new List<LootRow>();
            foreach(string table in LootTables) {
                var occurrences = new Dictionary<string,int>(StringComparer.Ordinal);
                foreach(var entry in Table(data,table).Where(entry => entry.Key is long && (long)entry.Key > 0).OrderBy(entry => (long)entry.Key)) {
                    var row = ReadLootRow(AsTable(entry.Value));
                    if(row == null) continue;
                    string identity = "A|" + row.Values[0];
                    if(row.Values[0].Length == 0) {
                        string signature = "L|" + row.Values[1] + "|" + row.Values[2];
                        int position;
                        occurrences.TryGetValue(signature,out position);
                        occurrences[signature] = ++position;
                        identity = signature + "|" + position.ToString(CultureInfo.InvariantCulture);
                    }
                    if(seen.Add(identity)) rows.Add(row);
                }
            }
            if(rows.Count == 0) return null;
            string payload = String.Join("\n",rows.OrderByDescending(row => row.TradedAt).Take(500)
                .Select(row => String.Join("|",row.Values)));
            byte[] dataBytes = Utf8.GetBytes("H|1|" + Checksum(Utf8.GetBytes(payload)) + "|" + payload);
            for(int index=0;index<dataBytes.Length;index++) dataBytes[index] = (byte)((dataBytes[index]+37+(index+1)%157)&255);
            string code = Convert.ToBase64String(dataBytes);
            if(code.Length>500000) throw new InvalidDataException("The loot history exceeds the Tracker's upload size limit.");
            return code;
        }

        private static LootRow ReadLootRow(Dictionary<object,object> record) {
            var values = LootFields.Select(field => Text(record,field).Trim()).ToArray();
            string item = values[1];
            Match link = LootItemLink.Match(item);
            if(link.Success) item=link.Groups[1].Value;
            else if(Regex.IsMatch(item,@"\A[0-9]+\z")) item="item:"+item;
            Match itemMatch = LootItem.Match(item);
            int itemId;
            if(item.Length>180 || !itemMatch.Success || !Int32.TryParse(itemMatch.Groups[1].Value,out itemId) || !ValidLootText(values[2],90)) return null;
            values[1]=item;
            if(values[0].Length==0) return values.Skip(3).All(String.IsNullOrEmpty) ? new LootRow(values,0) : null;

            Match award = LootId.Match(values[0]);
            string session=Text(record,"session"), index=Text(record,"index");
            if(!award.Success || (session.Length>0 && session!=award.Groups[1].Value) || (index.Length>0 && index!=award.Groups[2].Value) ||
                !ValidLootText(values[5],32) || !ValidLootText(values[8],90)) return null;
            if(values[3].Length>0 && !LootClasses.Contains(values[3]=values[3].ToUpperInvariant())) return null;
            if((values[4].Length>0 && !ValidLootText(values[4],90)) || (values[9].Length>0 && !ValidLootText(values[9],90))) return null;
            long traded, started, optional;
            if(!LootNumber(values[6],1,9999999999L,out traded) || !LootNumber(values[7],1,traded,out started)) return null;
            if(values[10].Length>0 && !LootNumber(values[10],started,traded,out optional)) return null;
            if(values[11].Length>0 && !LootNumber(values[11],0,999999,out optional)) return null;
            return new LootRow(values,traded);
        }

        private static bool ValidLootText(string value,int limit) {
            return value.Length>0 && Utf8.GetByteCount(value)<=limit && !LootBadText.IsMatch(value);
        }
        private static bool LootNumber(string text,long minimum,long maximum,out long result) {
            return Int64.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out result) && result>=minimum && result<=maximum &&
                result.ToString(CultureInfo.InvariantCulture)==text;
        }
        private sealed class LootRow {
            internal readonly string[] Values;
            internal readonly long TradedAt;
            internal LootRow(string[] values,long tradedAt) { Values=values; TradedAt=tradedAt; }
        }
    }
}
