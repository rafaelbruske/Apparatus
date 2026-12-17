using Apparatus.Core.Notch;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Apparatus.App;

/// <summary>Processor, memory and, on the tall card, graphics card and network.</summary>
public sealed class MetricsCardView : NotchCardView
{
    private sealed record Gauge(TextBlock Value, ProgressBar Bar);

    private readonly Gauge _cpu, _memory;
    private readonly Gauge? _gpu;
    private readonly TextBlock? _network;

    public MetricsCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        bool tall = card.Rows >= 2;
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = tall ? 8 : 6 };
        _cpu = Line(stack, "CPU");
        _memory = Line(stack, "Memória");
        if (tall)
        {
            _gpu = Line(stack, "GPU");
            _network = Text("", 11, opacity: 0.7);
            _network.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(_network);
        }
        Element = Shell(stack, new Thickness(10, 6, 10, 6));
        Hint(Element, "Desempenho do PC", tall ? "Uso do processador, da memória e da placa de vídeo, e a velocidade da rede." : "Uso do processador e da memória.");
    }

    private static Gauge Line(StackPanel stack, string name)
    {
        var value = Text("…", 12, bold: true);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        var header = new Grid();
        header.Children.Add(Text(name, 11, opacity: 0.7));
        header.Children.Add(value);
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 4 };
        var line = new StackPanel { Spacing = 2 };
        line.Children.Add(header);
        line.Children.Add(bar);
        stack.Children.Add(line);
        return new Gauge(value, bar);
    }

    public override async Task RefreshAsync()
    {
        if (await Owner.Performance.ReadAsync() is not { } reading) return;
        Show(_cpu, reading.Cpu);
        Prefix(_cpu, reading.Temperatures?.Cpu);
        Show(_memory, reading.MemoryTotal > 0 ? NotchMetrics.Percent(reading.MemoryUsed, reading.MemoryTotal) : null);
        if (reading.MemoryTotal > 0 && Card.Rows >= 2)
            _memory.Value.Text = $"{NotchFormat.Bytes(reading.MemoryUsed)} de {NotchFormat.Bytes(reading.MemoryTotal)}";
        if (_gpu is not null)
        {
            Show(_gpu, reading.Gpu);
            if (reading.Gpu is null) _gpu.Value.Text = "—";
            Prefix(_gpu, reading.Temperatures?.Gpu);
        }
        if (_network is not null)
            _network.Text = reading.Network is { } n ? $"↓ {NotchFormat.Rate(n.Down)}    ↑ {NotchFormat.Rate(n.Up)}" : "↓ …    ↑ …";
    }

    private static void Prefix(Gauge gauge, double? degrees)
    {
        if (degrees is { } d) gauge.Value.Text = $"{NotchFormat.Degrees(d)}  ·  {gauge.Value.Text}";
    }

    private static void Show(Gauge gauge, double? percent)
    {
        gauge.Value.Text = percent is { } p ? $"{p:0}%" : "…";
        gauge.Bar.Value = percent ?? 0;
    }
}
