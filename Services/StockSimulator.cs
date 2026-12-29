namespace JiaohaoOS.Services;

/// <summary>本地模拟行情：随机游走生成指数、自选股与日 K 线，无真实网络请求。</summary>
public sealed class StockSimulator
{
    public sealed class Candle
    {
        public DateTime Time { get; init; }
        public double Open { get; set; }
        public double High { get; set; }
        public double Low { get; set; }
        public double Close { get; set; }
        public double Volume { get; set; }
    }

    public sealed class Quote
    {
        public string Code { get; init; } = "";
        public string Name { get; init; } = "";
        public double Price { get; set; }
        public double ChangePercent { get; set; }
        public double Open { get; init; }
        public double High { get; set; }
        public double Low { get; set; }
        public IReadOnlyList<double> History { get; set; } = Array.Empty<double>();
        public List<Candle> Candles { get; init; } = new();
    }

    private readonly Random _rng = new();
    private readonly List<Quote> _quotes = new();
    private readonly List<double> _indexHistory = new();
    private readonly List<Candle> _indexCandles = new();
    private double _index = 19872.45;
    private double _indexOpen = 19872.45;
    private const int HistoryLen = 60;
    private const int CandleCount = 36;

    public IReadOnlyList<Quote> Quotes => _quotes;
    public IReadOnlyList<double> IndexHistory => _indexHistory;
    public IReadOnlyList<Candle> IndexCandles => _indexCandles;
    public double Index => _index;
    public double IndexChange => (_index - _indexOpen) / _indexOpen * 100;

    public StockSimulator()
    {
        // 美股自选：苹果 / 英伟达 / 亚马逊 / 微软 / 谷歌 / 特斯拉 / Meta / AMD（本地模拟，无网络请求）
        var seed = new (string Code, string Name, double Price)[]
        {
            ("AAPL", "苹果", 228.52),
            ("NVDA", "英伟达", 138.25),
            ("AMZN", "亚马逊", 224.80),
            ("MSFT", "微软", 428.60),
            ("GOOGL", "谷歌", 192.40),
            ("TSLA", "特斯拉", 352.60),
            ("META", "Meta", 612.35),
            ("AMD", "超威半导体", 138.90)
        };

        var dates = BuildTradingDays(CandleCount);
        foreach (var s in seed)
        {
            var candles = BuildCandles(dates, 0.022, 0.014);
            Normalize(candles, s.Price);
            double price = candles[^1].Close;

            var hist = new List<double>(HistoryLen);
            double p = price;
            for (int i = 0; i < HistoryLen; i++)
            {
                p *= 1 + (_rng.NextDouble() - 0.5) * 0.008;
                hist.Add(p);
            }
            _quotes.Add(new Quote
            {
                Code = s.Code, Name = s.Name, Price = price, Open = candles[0].Open,
                High = candles.Max(c => c.High), Low = candles.Min(c => c.Low),
                ChangePercent = (price - candles[0].Open) / candles[0].Open * 100,
                History = hist, Candles = candles
            });
        }

        // 纳斯达克指数日 K 线：最后一根收盘对齐当前指数
        _indexCandles.AddRange(BuildCandles(dates, 0.009, 0.005));
        Normalize(_indexCandles, _index);
        _index = _indexCandles[^1].Close;
        _indexOpen = _indexCandles[^1].Open;

        for (int i = 0; i < HistoryLen; i++)
        {
            double ratio = (double)i / HistoryLen;
            _indexHistory.Add(_indexCandles[0].Open + (_index - _indexCandles[0].Open) * ratio);
        }
    }

    private static List<DateTime> BuildTradingDays(int count)
    {
        var days = new List<DateTime>(count);
        var d = DateTime.Today;
        while (days.Count < count)
        {
            if (d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday)
                days.Add(d);
            d = d.AddDays(-1);
        }
        days.Reverse();
        return days;
    }

    private List<Candle> BuildCandles(List<DateTime> dates, double bodyVol, double wickVol)
    {
        var list = new List<Candle>(dates.Count);
        double prevClose = 100.0;
        // 轻微趋势段，让 K 线形态更真实
        double drift = (_rng.NextDouble() - 0.45) * 0.004;
        for (int i = 0; i < dates.Count; i++)
        {
            if (i % 9 == 0) drift = (_rng.NextDouble() - 0.45) * 0.004;
            double open = prevClose * (1 + (_rng.NextDouble() - 0.5) * 0.004);
            double close = open * (1 + drift + (_rng.NextDouble() - 0.5) * bodyVol);
            double high = Math.Max(open, close) * (1 + _rng.NextDouble() * wickVol);
            double low = Math.Min(open, close) * (1 - _rng.NextDouble() * wickVol);
            double vol = 0.6 + _rng.NextDouble() * 1.6 + Math.Abs(close - open) / open * 40;
            list.Add(new Candle
            {
                Time = dates[i], Open = open, High = high, Low = low, Close = close, Volume = vol
            });
            prevClose = close;
        }
        return list;
    }

    private static void Normalize(List<Candle> candles, double targetClose)
    {
        double last = candles[^1].Close;
        if (last <= 0) return;
        double k = targetClose / last;
        foreach (var c in candles)
        {
            c.Open *= k; c.High *= k; c.Low *= k; c.Close *= k;
        }
    }

    public void Tick()
    {
        _index *= 1 + (_rng.NextDouble() - 0.496) * 0.0045;
        _indexHistory.Add(_index);
        if (_indexHistory.Count > HistoryLen) _indexHistory.RemoveAt(0);

        if (_indexCandles.Count > 0)
        {
            var ic = _indexCandles[^1];
            ic.Close = _index;
            ic.High = Math.Max(ic.High, _index);
            ic.Low = Math.Min(ic.Low, _index);
            ic.Volume += 0.05;
        }

        foreach (var q in _quotes)
        {
            q.Price *= 1 + (_rng.NextDouble() - 0.495) * 0.012;
            q.High = Math.Max(q.High, q.Price);
            q.Low = Math.Min(q.Low, q.Price);
            q.ChangePercent = (q.Price - q.Open) / q.Open * 100;

            if (q.Candles.Count > 0)
            {
                var c = q.Candles[^1];
                c.Close = q.Price;
                c.High = Math.Max(c.High, q.Price);
                c.Low = Math.Min(c.Low, q.Price);
                c.Volume += 0.06;
            }

            var h = new List<double>(q.History) { q.Price };
            if (h.Count > HistoryLen) h.RemoveAt(0);
            q.History = h;
        }
    }
}
