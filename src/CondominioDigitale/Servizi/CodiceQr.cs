namespace CondominioDigitale.Servizi;

/// <summary>
/// Generatore minimo di QR code (modalità byte, correzione d'errore M, versioni 1–10:
/// fino a 213 byte, più che sufficienti per un link). Niente librerie esterne.
/// Segue lo standard ISO/IEC 18004; il risultato è una griglia di moduli (true = nero).
/// </summary>
public static class CodiceQr
{
    // Livello M, indice = versione (0 non usato).
    private static readonly int[] EccPerBlocco = [-1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26];
    private static readonly int[] NumeroBlocchi = [-1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5];

    public static bool[,] Genera(string testo)
    {
        var dati = System.Text.Encoding.UTF8.GetBytes(testo);

        var versione = 1;
        for (; versione <= 10; versione++)
            if (4 + (versione < 10 ? 8 : 16) + dati.Length * 8 <= CodewordDati(versione) * 8) break;
        if (versione > 10) throw new ArgumentException("Testo troppo lungo per il QR code.");

        // Flusso di bit: modalità byte (0100), lunghezza, dati, terminatore, riempimento.
        var bit = new List<bool>();
        void Aggiungi(int valore, int lunghezza)
        {
            for (var i = lunghezza - 1; i >= 0; i--) bit.Add(((valore >> i) & 1) != 0);
        }
        Aggiungi(0b0100, 4);
        Aggiungi(dati.Length, versione < 10 ? 8 : 16);
        foreach (var b in dati) Aggiungi(b, 8);
        var capacita = CodewordDati(versione) * 8;
        Aggiungi(0, Math.Min(4, capacita - bit.Count));
        Aggiungi(0, (8 - bit.Count % 8) % 8);
        for (var pad = 0xEC; bit.Count < capacita; pad ^= 0xEC ^ 0x11) Aggiungi(pad, 8);

        var codeword = new byte[bit.Count / 8];
        for (var i = 0; i < bit.Count; i++)
            if (bit[i]) codeword[i >> 3] |= (byte)(1 << (7 - (i & 7)));

        return new Griglia(versione).Costruisci(AggiungiEcc(codeword, versione));
    }

    private static int ModuliDati(int ver)
    {
        var r = (16 * ver + 128) * ver + 64;
        if (ver >= 2)
        {
            var n = ver / 7 + 2;
            r -= (25 * n - 10) * n - 55;
            if (ver >= 7) r -= 36;
        }
        return r;
    }

    private static int CodewordDati(int ver) => ModuliDati(ver) / 8 - EccPerBlocco[ver] * NumeroBlocchi[ver];

    private static byte[] AggiungiEcc(byte[] dati, int ver)
    {
        int blocchi = NumeroBlocchi[ver], lungEcc = EccPerBlocco[ver];
        var totali = ModuliDati(ver) / 8;
        var corti = blocchi - totali % blocchi;
        var lungCorto = totali / blocchi;
        var divisore = Divisore(lungEcc);

        var elenco = new List<byte[]>();
        for (int i = 0, k = 0; i < blocchi; i++)
        {
            var lung = lungCorto - lungEcc + (i < corti ? 0 : 1);
            var parte = dati[k..(k + lung)];
            k += lung;
            var ecc = Resto(parte, divisore);
            var blocco = new byte[lungCorto + 1];
            parte.CopyTo(blocco, 0);
            ecc.CopyTo(blocco, lungCorto + 1 - lungEcc);
            elenco.Add(blocco);
        }

        var risultato = new List<byte>(totali);
        for (var i = 0; i < lungCorto + 1; i++)
            for (var j = 0; j < blocchi; j++)
                if (i != lungCorto - lungEcc || j >= corti)
                    risultato.Add(elenco[j][i]);
        return [.. risultato];
    }

    private static byte[] Divisore(int grado)
    {
        var r = new byte[grado];
        r[grado - 1] = 1;
        byte radice = 1;
        for (var i = 0; i < grado; i++)
        {
            for (var j = 0; j < grado; j++)
            {
                r[j] = Moltiplica(r[j], radice);
                if (j + 1 < grado) r[j] ^= r[j + 1];
            }
            radice = Moltiplica(radice, 2);
        }
        return r;
    }

    private static byte[] Resto(byte[] dati, byte[] divisore)
    {
        var r = new byte[divisore.Length];
        foreach (var b in dati)
        {
            var fattore = (byte)(b ^ r[0]);
            Array.Copy(r, 1, r, 0, r.Length - 1);
            r[^1] = 0;
            for (var i = 0; i < r.Length; i++) r[i] ^= Moltiplica(divisore[i], fattore);
        }
        return r;
    }

    // Moltiplicazione nel campo GF(2^8) con polinomio 0x11D.
    private static byte Moltiplica(byte x, byte y)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return (byte)z;
    }

    private sealed class Griglia(int versione)
    {
        private readonly int n = versione * 4 + 17;
        private bool[,] moduli = null!;
        private bool[,] funzione = null!;

        public bool[,] Costruisci(byte[] codeword)
        {
            moduli = new bool[n, n];
            funzione = new bool[n, n];
            DisegnaSchemi();
            DisegnaCodeword(codeword);

            int migliore = 0, minimo = int.MaxValue;
            for (var m = 0; m < 8; m++)
            {
                ApplicaMaschera(m);
                DisegnaFormato(m);
                var p = Penalita();
                if (p < minimo) { minimo = p; migliore = m; }
                ApplicaMaschera(m); // annulla (XOR)
            }
            ApplicaMaschera(migliore);
            DisegnaFormato(migliore);
            return moduli;
        }

        // Coordinate: x = colonna, y = riga.
        private void Imposta(int x, int y, bool nero)
        {
            moduli[y, x] = nero;
            funzione[y, x] = true;
        }

        private void DisegnaSchemi()
        {
            for (var i = 0; i < n; i++)
            {
                Imposta(6, i, i % 2 == 0);
                Imposta(i, 6, i % 2 == 0);
            }
            Mirino(3, 3);
            Mirino(n - 4, 3);
            Mirino(3, n - 4);

            var pos = PosizioniAllineamento();
            var c = pos.Length;
            for (var i = 0; i < c; i++)
                for (var j = 0; j < c; j++)
                    if (!(i == 0 && j == 0 || i == 0 && j == c - 1 || i == c - 1 && j == 0))
                        Allineamento(pos[i], pos[j]);

            DisegnaFormato(0); // riserva le aree, valori veri dopo la scelta della maschera
            DisegnaVersione();
        }

        private void Mirino(int x, int y)
        {
            for (var dy = -4; dy <= 4; dy++)
                for (var dx = -4; dx <= 4; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx < 0 || xx >= n || yy < 0 || yy >= n) continue;
                    var d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    Imposta(xx, yy, d != 2 && d != 4);
                }
        }

        private void Allineamento(int x, int y)
        {
            for (var dy = -2; dy <= 2; dy++)
                for (var dx = -2; dx <= 2; dx++)
                    Imposta(x + dx, y + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        }

        private int[] PosizioniAllineamento()
        {
            if (versione == 1) return [];
            var c = versione / 7 + 2;
            var passo = (versione * 4 + c * 2 + 1) / (c * 2 - 2) * 2;
            var r = new int[c];
            r[0] = 6;
            for (int i = c - 1, p = n - 7; i >= 1; i--, p -= passo) r[i] = p;
            return r;
        }

        private void DisegnaFormato(int maschera)
        {
            var dati = (0 << 3) | maschera; // livello M = 00
            var resto = dati;
            for (var i = 0; i < 10; i++) resto = (resto << 1) ^ ((resto >> 9) * 0x537);
            var b = ((dati << 10) | resto) ^ 0x5412;
            bool Bit(int i) => ((b >> i) & 1) != 0;

            for (var i = 0; i <= 5; i++) Imposta(8, i, Bit(i));
            Imposta(8, 7, Bit(6));
            Imposta(8, 8, Bit(7));
            Imposta(7, 8, Bit(8));
            for (var i = 9; i < 15; i++) Imposta(14 - i, 8, Bit(i));

            for (var i = 0; i < 8; i++) Imposta(n - 1 - i, 8, Bit(i));
            for (var i = 8; i < 15; i++) Imposta(8, n - 15 + i, Bit(i));
            Imposta(8, n - 8, true);
        }

        private void DisegnaVersione()
        {
            if (versione < 7) return;
            var resto = versione;
            for (var i = 0; i < 12; i++) resto = (resto << 1) ^ ((resto >> 11) * 0x1F25);
            var b = (versione << 12) | resto;
            for (var i = 0; i < 18; i++)
            {
                var nero = ((b >> i) & 1) != 0;
                int a = n - 11 + i % 3, c = i / 3;
                Imposta(a, c, nero);
                Imposta(c, a, nero);
            }
        }

        private void DisegnaCodeword(byte[] dati)
        {
            var i = 0;
            for (var destra = n - 1; destra >= 1; destra -= 2)
            {
                if (destra == 6) destra = 5;
                for (var v = 0; v < n; v++)
                    for (var j = 0; j < 2; j++)
                    {
                        var x = destra - j;
                        var suGiu = ((destra + 1) & 2) == 0;
                        var y = suGiu ? n - 1 - v : v;
                        if (!funzione[y, x] && i < dati.Length * 8)
                        {
                            moduli[y, x] = ((dati[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                            i++;
                        }
                    }
            }
        }

        private void ApplicaMaschera(int m)
        {
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var inverti = m switch
                    {
                        0 => (x + y) % 2 == 0,
                        1 => y % 2 == 0,
                        2 => x % 3 == 0,
                        3 => (x + y) % 3 == 0,
                        4 => (x / 3 + y / 2) % 2 == 0,
                        5 => x * y % 2 + x * y % 3 == 0,
                        6 => (x * y % 2 + x * y % 3) % 2 == 0,
                        _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
                    };
                    if (inverti && !funzione[y, x]) moduli[y, x] = !moduli[y, x];
                }
        }

        // Penalità semplificata (sequenze, blocchi 2x2, equilibrio): basta a scegliere una maschera leggibile.
        private int Penalita()
        {
            var p = 0;
            for (var y = 0; y < n; y++)
            {
                int run = 1, runC = 1;
                for (var x = 1; x < n; x++)
                {
                    if (moduli[y, x] == moduli[y, x - 1]) { run++; if (run == 5) p += 3; else if (run > 5) p++; }
                    else run = 1;
                    if (moduli[x, y] == moduli[x - 1, y]) { runC++; if (runC == 5) p += 3; else if (runC > 5) p++; }
                    else runC = 1;
                }
            }
            var neri = 0;
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    if (moduli[y, x]) neri++;
                    if (x < n - 1 && y < n - 1 && moduli[y, x] == moduli[y, x + 1]
                        && moduli[y, x] == moduli[y + 1, x] && moduli[y, x] == moduli[y + 1, x + 1]) p += 3;
                }
            var totale = n * n;
            p += (Math.Abs(neri * 20 - totale * 10) + totale - 1) / totale * 10;
            return p;
        }
    }
}
