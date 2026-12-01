// Compares a hand-made Tiled map with the ROM-derived stage grid.
// Tile ids differ between the two tilesets, so the comparison looks for a consistent
// id -> super-tile correspondence at each (column, row) alignment.
public static class TmxComparer {
    public static void Run(string romPath, string tmxPath, int stageNumber) {
        var cartridge = new Cartridge(romPath);
        var layout = new StageLayout(cartridge.prgROM);
        var stage = layout.Load(stageNumber);
        var mine = StageLayout.BuildGrid(stage, out int myCols, out int myRows);

        var text = File.ReadAllText(tmxPath);
        var layerMatch = System.Text.RegularExpressions.Regex.Match(text, "<layer[^>]*name=\"Background\"[^>]*width=\"(\\d+)\" height=\"(\\d+)\">\\s*<data encoding=\"csv\">(.*?)</data>", System.Text.RegularExpressions.RegexOptions.Singleline);
        int theirCols = int.Parse(layerMatch.Groups[1].Value), theirRows = int.Parse(layerMatch.Groups[2].Value);
        var theirs = layerMatch.Groups[3].Value.Split(new[] { ',', '\r', '\n', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        Console.WriteLine($"ROM grid {myCols}x{myRows}, hand-made grid {theirCols}x{theirRows}, distinct ids {theirs.Distinct().Count()} vs {mine.Distinct().Count()} super-tiles in use");

        var results = new List<(int dx, int dy, int overlap, double toRom, double fromRom)>();
        for (int dy = -2; dy <= 2; dy++) {
            for (int dx = -4; dx <= theirCols - myCols + 4; dx++) {
                var pairs = new Dictionary<(int, int), int>();
                int overlap = 0;
                for (int r = 0; r < myRows; r++) {
                    for (int c = 0; c < myCols; c++) {
                        int tr = r + dy, tc = c + dx;
                        if (tr < 0 || tr >= theirRows || tc < 0 || tc >= theirCols) continue;
                        var key = (theirs[tr * theirCols + tc], (int)mine[r * myCols + c]);
                        pairs[key] = pairs.GetValueOrDefault(key) + 1;
                        overlap++;
                    }
                }
                if (overlap == 0) continue;
                // Purity: how well a single id predicts the other, in each direction.
                double toRom = pairs.GroupBy(p => p.Key.Item1).Sum(g => g.Max(p => p.Value)) / (double)overlap;
                double fromRom = pairs.GroupBy(p => p.Key.Item2).Sum(g => g.Max(p => p.Value)) / (double)overlap;
                results.Add((dx, dy, overlap, toRom, fromRom));
            }
        }

        Console.WriteLine("best alignments (hand-made col = ROM col + dx, row = ROM row + dy):");
        foreach (var r in results.OrderByDescending(r => r.toRom + r.fromRom).Take(8)) {
            Console.WriteLine($"  dx={r.dx,3} dy={r.dy,2} overlap={r.overlap,3} theirs->ROM={r.toRom:P0} ROM->theirs={r.fromRom:P0}");
        }

        var best = results.OrderByDescending(r => r.toRom + r.fromRom).First();
        var table = new Dictionary<int, Dictionary<int, int>>();
        for (int r = 0; r < myRows; r++) {
            for (int c = 0; c < myCols; c++) {
                int tr = r + best.dy, tc = c + best.dx;
                if (tr < 0 || tr >= theirRows || tc < 0 || tc >= theirCols) continue;
                int id = theirs[tr * theirCols + tc], st = mine[r * myCols + c];
                if (!table.ContainsKey(id)) table[id] = new Dictionary<int, int>();
                table[id][st] = table[id].GetValueOrDefault(st) + 1;
            }
        }
        Console.WriteLine($"id mapping at dx={best.dx} dy={best.dy} (hand-made id: ROM super-tile x count):");
        foreach (var kv in table.OrderBy(k => k.Key)) {
            Console.WriteLine($"  {kv.Key,3}: " + string.Join(", ", kv.Value.OrderByDescending(v => v.Value).Take(5).Select(v => $"{v.Key:X2}x{v.Value}")));
        }

        // Per-screen agreement using the modal ROM super-tile -> hand-made id mapping at the best alignment.
        var forward = new Dictionary<int, int>();
        foreach (var group in table.SelectMany(t => t.Value.Select(v => (id: t.Key, st: v.Key, n: v.Value))).GroupBy(x => x.st)) {
            forward[group.Key] = group.OrderByDescending(x => x.n).First().id;
        }
        Console.WriteLine("per ROM screen: agreement at the global alignment, and the best local column shift:");
        for (int sc = 0; sc < myCols / 8; sc++) {
            double At(int dx) {
                int ok = 0, total = 0;
                for (int r = 0; r < myRows; r++) {
                    for (int c = sc * 8; c < sc * 8 + 8; c++) {
                        int tr = r + best.dy, tc = c + dx;
                        if (tr < 0 || tr >= theirRows || tc < 0 || tc >= theirCols) continue;
                        total++;
                        if (forward[mine[r * myCols + c]] == theirs[tr * theirCols + tc]) ok++;
                    }
                }
                return total == 0 ? 0 : ok / (double)total;
            }
            int bestShift = Enumerable.Range(-6, 13 + theirCols - myCols).OrderByDescending(At).First();
            Console.WriteLine($"  screen {sc,2}: {At(best.dx):P0} at dx={best.dx}, best {At(bestShift):P0} at dx={bestShift}");
        }
    }
}
