using System.Globalization;

namespace Nova.Core;

/// <summary>
/// Small expression evaluator: + - * / ^ ( ) , postfix % and !, implicit multiplication,
/// functions (sqrt, sin, cos, tan, asin, acos, atan, ln, log, log2, abs, round, floor, ceil, exp)
/// and constants (pi, e). Accepts "," as decimal separator and x × ÷ : as operators.
/// </summary>
public static class Calculator
{
    public static bool TryEvaluate(string input, out double result)
    {
        result = 0;
        var s = new string(input.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();
        if (s.Length < 2) return false;
        if (s.StartsWith('=')) s = s[1..];

        bool hasOperatorOrFunc = s.IndexOfAny(['+', '-', '*', '/', '^', '%', '!', '(', '×', '÷', ':', 'x']) >= 0
                                 || s.Contains("pi") || s.Contains('π');
        if (!hasOperatorOrFunc) return false;
        if (!s.Any(c => char.IsDigit(c) || c == 'π') && !s.Contains("pi")) return false;

        try
        {
            var p = new Parser(s);
            result = p.ParseExpression();
            if (!p.AtEnd) return false;
            return double.IsFinite(result);
        }
        catch
        {
            return false;
        }
    }

    public static string Format(double v, bool grouping)
    {
        if (Math.Abs(v) >= 1e15 || (v != 0 && Math.Abs(v) < 1e-9))
            return v.ToString("G12", CultureInfo.CurrentCulture);
        v = Math.Round(v, 10);
        return v.ToString(grouping ? "#,0.##########" : "0.##########", CultureInfo.CurrentCulture);
    }

    private sealed class Parser(string s)
    {
        private int _pos;

        public bool AtEnd => _pos >= s.Length;
        private char Peek => _pos < s.Length ? s[_pos] : '\0';
        private char PeekAt(int o) => _pos + o < s.Length ? s[_pos + o] : '\0';

        public double ParseExpression()
        {
            double v = ParseTerm();
            while (true)
            {
                if (Peek == '+') { _pos++; v += ParseTerm(); }
                else if (Peek == '-') { _pos++; v -= ParseTerm(); }
                else return v;
            }
        }

        private double ParseTerm()
        {
            double v = ParseUnary();
            while (true)
            {
                char c = Peek;
                if (c == '*' && PeekAt(1) != '*' || c == '×' || (c == 'x' && !char.IsLetter(PeekAt(1))))
                {
                    _pos++; v *= ParseUnary();
                }
                else if (c == '/' || c == '÷' || c == ':')
                {
                    _pos++;
                    double d = ParseUnary();
                    if (d == 0) throw new DivideByZeroException();
                    v /= d;
                }
                else if (c == '(' || char.IsLetter(c) || c == 'π')
                {
                    v *= ParseUnary(); // implicit multiplication: 2pi, 3(4+1)
                }
                else return v;
            }
        }

        private double ParseUnary()
        {
            if (Peek == '-') { _pos++; return -ParseUnary(); }
            if (Peek == '+') { _pos++; return ParseUnary(); }
            return ParsePower();
        }

        private double ParsePower()
        {
            double b = ParsePostfix();
            if (Peek == '^') { _pos++; return Math.Pow(b, ParseUnary()); }
            if (Peek == '*' && PeekAt(1) == '*') { _pos += 2; return Math.Pow(b, ParseUnary()); }
            return b;
        }

        private double ParsePostfix()
        {
            double v = ParsePrimary();
            while (true)
            {
                if (Peek == '%') { _pos++; v /= 100; }
                else if (Peek == '!')
                {
                    _pos++;
                    if (v < 0 || v > 170 || v != Math.Floor(v)) throw new ArgumentException();
                    double f = 1;
                    for (int i = 2; i <= (int)v; i++) f *= i;
                    v = f;
                }
                else return v;
            }
        }

        private double ParsePrimary()
        {
            char c = Peek;
            if (c == '(')
            {
                _pos++;
                double v = ParseExpression();
                if (Peek != ')') throw new FormatException();
                _pos++;
                return v;
            }
            if (char.IsDigit(c) || c == '.' || c == ',') return ParseNumber();
            if (c == 'π') { _pos++; return Math.PI; }
            if (char.IsLetter(c))
            {
                int start = _pos;
                while (char.IsLetterOrDigit(Peek)) _pos++;
                var name = s[start.._pos];
                switch (name)
                {
                    case "pi": return Math.PI;
                    case "e": return Math.E;
                }
                Func<double, double> fn = name switch
                {
                    "sqrt" or "pierw" => Math.Sqrt,
                    "sin" => Math.Sin,
                    "cos" => Math.Cos,
                    "tan" or "tg" => Math.Tan,
                    "asin" => Math.Asin,
                    "acos" => Math.Acos,
                    "atan" => Math.Atan,
                    "ln" => Math.Log,
                    "log" => Math.Log10,
                    "log2" => Math.Log2,
                    "abs" => Math.Abs,
                    "round" => Math.Round,
                    "floor" => Math.Floor,
                    "ceil" => Math.Ceiling,
                    "exp" => Math.Exp,
                    _ => throw new FormatException(),
                };
                if (Peek != '(') throw new FormatException();
                _pos++;
                double arg = ParseExpression();
                if (Peek != ')') throw new FormatException();
                _pos++;
                return fn(arg);
            }
            throw new FormatException();
        }

        private double ParseNumber()
        {
            int start = _pos;
            while (char.IsDigit(Peek) || Peek == '.' || Peek == ',') _pos++;
            var raw = s[start.._pos];
            // "1,000.5" → 1000.5 ; "12,5" → 12.5
            if (raw.Contains('.') && raw.Contains(',')) raw = raw.Replace(",", "");
            else raw = raw.Replace(',', '.');
            if (raw.Count(ch => ch == '.') > 1) throw new FormatException();
            return double.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
