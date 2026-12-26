using System;

// User-adjustable proportions. A value of 1 keeps the original PawCursor dimensions.
internal sealed class BodySettings
{
    public const int Count = 14;
    static readonly string[] Names = { "Head scale", "Head width", "Head height", "Body length", "Body width", "Body roundness", "Front legs", "Back legs", "Leg thickness", "Ear size", "Ear width", "Ear spread", "Tail length", "Tail thickness" };
    readonly double[] values = new double[Count];
    public BodySettings() { Reset(); }
    public double this[int index] { get { return values[index]; } set { values[index] = Clamp(value); } }
    public static string Name(int index) { return Names[index]; }
    static double Clamp(double v) { return Math.Max(.55, Math.Min(1.65, v)); }
    public void Reset() { for (int i = 0; i < Count; i++) values[i] = 1.0; }
    public double[] ToArray() { return (double[])values.Clone(); }
    public void FromArray(double[] data) { if (data == null) return; for (int i = 0; i < Count && i < data.Length; i++) values[i] = Clamp(data[i]); }
    public string Serialize() { return String.Join(",", Array.ConvertAll(values, v => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))); }
    public bool TryParse(string text)
    {
        if (String.IsNullOrWhiteSpace(text)) return false;
        string[] parts = text.Split(','); if (parts.Length != Count) return false;
        double[] parsed = new double[Count];
        for (int i = 0; i < Count; i++) if (!Double.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out parsed[i])) return false;
        FromArray(parsed); return true;
    }
}
