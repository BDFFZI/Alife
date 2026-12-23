using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Alife.Function.Speech.BertVITS2;

sealed class ChinesePronunciation
{
    public ChinesePronunciation(string path)
    {
        foreach (string line in File.ReadLines(path))
        {
            string[] columns = line.Split(' ');
            string word = columns[0];
            Unit[] pronunciation = new Unit[word.Length];
            for (int i = 0; i < word.Length; i++)
            {
                int index = i * 4 + 1;
                pronunciation[i] = new Unit(int.Parse(columns[index]), int.Parse(columns[index + 1]),
                    int.Parse(columns[index + 2]), int.Parse(columns[index + 3]));
            }
            words.Add(word, pronunciation);
            longest = Math.Max(longest, word.Length);
        }
    }

    public IEnumerable<string> Split(string text)
    {
        string[] letters = ["诶","比","西","迪","伊","艾弗","吉","艾尺","爱","杰","开","艾勒","艾姆",
            "恩","欧","皮","丘","阿尔","艾斯","提","优","维","达不溜","艾克斯","歪","贼德"];
        StringBuilder sentence = new();
        foreach (char symbol in text)
        {
            if (char.IsWhiteSpace(symbol)) continue;
            if (char.IsAsciiLetter(symbol))
                sentence.Append(letters[char.ToUpperInvariant(symbol) - 'A']);
            else if (char.IsAsciiDigit(symbol))
                sentence.Append("零一二三四五六七八九"[symbol - '0']);
            else
            {
                char value = symbol switch {
                    '！' => '!', '？' => '?', '。' => '.', '，' or '；' or '：' or '、' or ':' or ';' => ',',
                    '嗯' => '恩', '呣' => '母', '～' or '~' or '—' => '-', _ => symbol
                };
                if (words.ContainsKey(value.ToString())) sentence.Append(value);
            }
            if (sentence.Length >= 120 || sentence.Length >= 48 && symbol is '。' or '！' or '？' or '，')
            {
                yield return sentence.ToString();
                sentence.Clear();
            }
        }
        if (sentence.Length > 0) yield return sentence.ToString();
    }

    public (long[] Tokens, long[] Phones, long[] Tones, int[] Counts) Encode(string text)
    {
        Unit[] units = new Unit[text.Length + 2];
        units[0] = new Unit(101, 0, -1, 0);
        units[^1] = new Unit(102, 0, -1, 0);
        for (int i = 0; i < text.Length;)
        {
            int size = Math.Min(longest, text.Length - i);
            Unit[]? word;
            while (words.TryGetValue(text.Substring(i, size), out word) == false) size--;
            word.CopyTo(units, i + 1);
            i += size;
        }

        for (int i = 0; i < text.Length; i++)
        {
            int tone = units[i + 1].Tone;
            int next = units[i + 2].Tone;
            if ("的吗啊呀啦吧了呢们".Contains(text[i])) tone = 5;
            if (text[i] == '一' && next != 0 && (i == 0 || text[i - 1] != '第')) tone = next == 4 ? 2 : 4;
            if (text[i] == '不' && next == 4) tone = 2;
            if (i > 0 && text[i] is '来' or '去' && "上下进出回过起开".Contains(text[i - 1]) &&
                (i < 2 || text[i - 2] != '一' || text[i - 1] != '起')) tone = 5;
            units[i + 1].Tone = tone;
        }
        for (int i = 1; i <= text.Length; i++)
        {
            if (units[i].Tone != 3 || units[i + 1].Tone != 3) continue;
            units[i].Tone = 2;
            i++;
        }

        // 每个音素后插入空白，首个空白归入 CLS 的特征重复次数。
        long[] tokens = new long[units.Length];
        int[] counts = new int[units.Length];
        int length = 1;
        for (int i = 0; i < units.Length; i++)
        {
            tokens[i] = units[i].Token;
            counts[i] = units[i].Final < 0 ? 2 : 4;
            length += counts[i];
        }
        counts[0]++;
        long[] phones = new long[length];
        long[] tones = new long[length];
        int position = 1;
        foreach (Unit unit in units)
        {
            phones[position] = unit.Initial;
            tones[position] = unit.Tone;
            position += 2;
            if (unit.Final < 0) continue;
            phones[position] = unit.Final;
            tones[position] = unit.Tone;
            position += 2;
        }
        return (tokens, phones, tones, counts);
    }

    record struct Unit(int Token, int Initial, int Final, int Tone);
    readonly Dictionary<string, Unit[]> words = new();
    readonly int longest;
}
