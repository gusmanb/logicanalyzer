using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit.Document;
using LogicAnalyzer.Classes;
using LogicAnalyzer.Extensions;
using LogicAnalyzer.Interfaces;
using SharedDriver;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;

namespace LogicAnalyzer.Controls
{
    public partial class SampleViewer : UserControl, ISampleDisplay, IRegionDisplay, IMarkerDisplay
    {
        const int MIN_CHANNEL_HEIGHT = 48;

        public int PreSamples { get; set; }
        public int[]? Bursts { get; set; }
        private AnalyzerChannel[]? channels;
        public int VisibleSamples { get; private set; }
        public int FirstSample { get; private set; }
        public int? UserMarker { get; private set; }
        public int? SecondMarker { get; private set; }

        bool updating = false;

        public event EventHandler<int>? PanRequested;

        bool dragging = false;
        double dragStartX;
        int dragStartFirst;

        interval? hoverInterval = null;
        int hoverChannel = -1;
        string? hoverInfo = null;
        int sampleFrequency = 1;

        List<SampleRegion> regions = new List<SampleRegion>();
        List<interval[]> intervals = new List<interval[]>();

        public SampleRegion[] Regions { get { return regions.ToArray(); } }

        //List<ProtocolAnalyzedChannel> analysisData = new List<ProtocolAnalyzedChannel>();
        Color sampleLineColor = Color.FromRgb(60, 60, 60);
        Color sampleDashColor = Color.FromArgb(60, 60, 60, 60);
        Color triggerLineColor = Colors.White;
        Color burstLineColor = Colors.Azure;

        public SampleViewer()
        {
            InitializeComponent();
            this.PointerMoved += SampleViewer_PointerMoved;
            this.PointerPressed += SampleViewer_PointerPressed;
            this.PointerReleased += SampleViewer_PointerReleased;
            this.PointerCaptureLost += SampleViewer_PointerCaptureLost;
            this.PointerExited += SampleViewer_PointerExited;
        }

        private void SampleViewer_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (VisibleSamples == 0 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                return;

            dragging = true;
            dragStartX = e.GetPosition(this).X;
            dragStartFirst = FirstSample;
            e.Pointer.Capture(this);
            this.Cursor = new Cursor(StandardCursorType.SizeWestEast);
            ClearHover();
        }

        private void SampleViewer_PointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            EndDrag();
        }

        private void SampleViewer_PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
        {
            EndDrag();
        }

        private void SampleViewer_PointerExited(object? sender, PointerEventArgs e)
        {
            if (!dragging)
                ClearHover();
        }

        private void EndDrag()
        {
            if (!dragging)
                return;

            dragging = false;
            this.Cursor = null;
        }

        private void ClearHover()
        {
            if (hoverInterval == null)
                return;

            hoverInterval = null;
            hoverChannel = -1;
            this.InvalidateVisual();
        }

        private void SampleViewer_PointerMoved(object? sender, PointerEventArgs e)
        {
            if (VisibleSamples == 0)
                return;

            double sampleWidth = Bounds.Width / (double)VisibleSamples;
            var position = e.GetPosition(this);

            if (dragging)
            {
                int target = dragStartFirst + (int)Math.Round((dragStartX - position.X) / sampleWidth);
                PanRequested?.Invoke(this, target);
                return;
            }

            if (intervals.Count == 0 || channels == null)
                return;

            var curSample = (int)(position.X / sampleWidth) + FirstSample;
            var visibleChannels = channels.Where(c => !c.Hidden).ToArray();

            if (visibleChannels.Length == 0)
                return;

            var curChan = (int)(position.Y / (Bounds.Height / visibleChannels.Length));

            if (curChan < 0 || curChan >= visibleChannels.Length)
            {
                ClearHover();
                return;
            }

            var chan = visibleChannels[curChan];
            int idx = Array.IndexOf(channels, chan);

            if (idx == -1 || idx >= intervals.Count)
            {
                ClearHover();
                return;
            }

            var found = intervals[idx].FirstOrDefault(i => i.start <= curSample && i.end > curSample);

            if (found == null)
            {
                ClearHover();
                return;
            }

            if (found != hoverInterval || curChan != hoverChannel)
            {
                hoverInterval = found;
                hoverChannel = curChan;
                hoverInfo = MeasureClock(intervals[idx], Array.IndexOf(intervals[idx], found));
                this.InvalidateVisual();
            }
        }

        public void SetChannels(AnalyzerChannel[]? Channels, int SampleFrequency)
        {
            channels = Channels;
            hoverInterval = null;
            hoverChannel = -1;
            hoverInfo = null;
            sampleFrequency = Math.Max(SampleFrequency, 1);

            ComputeIntervals(SampleFrequency);

            this.InvalidateVisual();
        }

        private void ComputeIntervals(int sampleFrequency)
        {
            intervals.Clear();

            if (channels == null)
                return;

            for (int buc = 0; buc < channels.Length; buc++)
            {
                List<interval> chanIntervals = new List<interval>();

                AnalyzerChannel channel = channels[buc];

                if (channel.Samples == null || channel.Samples.Length == 0)
                    continue;

                byte lastSample = channel.Samples[0];
                int lastSampleIndex = 0;
                double lastSampleTime = 0;

                for (int curSample = 1; curSample < channel.Samples.Length; curSample++)
                {
                    byte sample = channel.Samples[curSample];

                    if (sample != lastSample)
                    {
                        interval newInterval = new interval();
                        newInterval.start = lastSampleIndex;
                        newInterval.end = curSample;
                        newInterval.duration = (curSample - lastSampleIndex) / (double)sampleFrequency;
                        newInterval.value = lastSample != 0;

                        chanIntervals.Add(newInterval);

                        lastSample = sample;
                        lastSampleIndex = curSample;
                        lastSampleTime = curSample / (double)sampleFrequency;
                    }
                }

                interval lastInterval = new interval();
                lastInterval.start = lastSampleIndex;
                lastInterval.end = channel.Samples.Length;
                lastInterval.duration = (channel.Samples.Length - lastSampleIndex) / (double)sampleFrequency;
                lastInterval.value = lastSample != 0;

                chanIntervals.Add(lastInterval);

                intervals.Add(chanIntervals.ToArray());

            }

        }

        public void BeginUpdate()
        {
            updating = true;
        }

        public void EndUpdate()
        {
            updating = false;
            this.InvalidateVisual();
        }
        
        #region Interfaces

        public void AddRegion(SampleRegion Region)
        {
            regions.Add(Region);
            this.InvalidateVisual();
        }
        public void AddRegions(IEnumerable<SampleRegion> Regions)
        {
            regions.AddRange(Regions);
            this.InvalidateVisual();
        }
        public bool RemoveRegion(SampleRegion Region)
        {
            var res = regions.Remove(Region);

            if(res)
                this.InvalidateVisual();

            return res;
        }
        public void ClearRegions()
        {
            regions.Clear();
            this.InvalidateVisual();
        }
        public void UpdateVisibleSamples(int FirstSample, int VisibleSamples)
        {
            this.FirstSample = FirstSample;
            this.VisibleSamples = VisibleSamples;

            if(!updating)
                this.InvalidateVisual();
        }
        public void SetUserMarkers(int? First, int? Second)
        {
            this.UserMarker = First;
            this.SecondMarker = Second;

            if (!updating)
                this.InvalidateVisual();
        }

        private bool IsUserMarker(int sample)
        {
            return (UserMarker != null && UserMarker == sample) || (SecondMarker != null && SecondMarker == sample);
        }
        #endregion

        public override void Render(DrawingContext context)
        {

            if (channels == null || channels.Length == 0 || channels[0].Samples == null || channels[0].Samples.Length == 0)
                return;

            var visibleChannels = channels.Where(c => !c.Hidden).ToArray();

            int ChannelCount = visibleChannels.Length;

            if(ChannelCount == 0)
                return;

            int minSize = ChannelCount * MIN_CHANNEL_HEIGHT;

            if (this.MinHeight != minSize)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    this.MinHeight = minSize;
                });
            }

            base.Render(context);
            Rect thisBounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
            using (context.PushClip(thisBounds))
            {
                if (VisibleSamples == 0 || updating)
                    return;

                double channelHeight = thisBounds.Height / (double)ChannelCount;
                double sampleWidth = thisBounds.Width / (double)VisibleSamples;
                double margin = channelHeight / 5;

                int lastSample = Math.Min(VisibleSamples + FirstSample, visibleChannels[0].Samples.Length);

                
                for (int chan = 0; chan < ChannelCount; chan++)
                {
                    context.FillRectangle(GraphicObjectsCache.GetBrush(AnalyzerColors.BgChannelColors[chan % 2]), new Rect(0, chan * channelHeight, thisBounds.Width, channelHeight));
                }
                
                if (regions.Count > 0)
                {
                    foreach (var region in regions)
                    {
                        int first = Math.Min(region.FirstSample, region.LastSample);
                        double start = (first - FirstSample) * sampleWidth;
                        double end = sampleWidth * region.SampleCount;
                        context.FillRectangle(GraphicObjectsCache.GetBrush(region.RegionColor), new Rect(start, 0, end, this.Bounds.Height));
                    }
                }

                channelRenderStatus[] renders = new channelRenderStatus[ChannelCount];

                for (int curSample = FirstSample; curSample < lastSample; curSample++)
                {
                    double lineX = (curSample - FirstSample) * sampleWidth;

                    if (VisibleSamples < 201)
                    {
                        context.DrawLine(GraphicObjectsCache.GetPen(sampleLineColor, 1), new Point(lineX + sampleWidth / 2, 0), new Point(lineX + sampleWidth / 2, thisBounds.Height));

                        if (VisibleSamples < 101)
                        {
                            context.DrawLine(GraphicObjectsCache.GetPen(sampleDashColor, 1), new Point(lineX, 0), new Point(lineX, thisBounds.Height));
                        }

                    }

                    if (curSample == PreSamples)
                        context.DrawLine(GraphicObjectsCache.GetPen(triggerLineColor, 2), new Point(lineX, 0), new Point(lineX, thisBounds.Height));

                    if (Bursts != null)
                    {
                        if (Bursts.Any(b => b == curSample))
                        {
                            context.DrawLine(GraphicObjectsCache.GetPen(burstLineColor, 2, DashStyle.DashDot), new Point(lineX, 0), new Point(lineX, thisBounds.Height));
                        }
                    }

                    if (IsUserMarker(curSample))
                        context.DrawLine(GraphicObjectsCache.GetPen(AnalyzerColors.UserLineColor, 2, DashStyle.DashDot), new Point(lineX, 0), new Point(lineX, thisBounds.Height));

                    if (curSample == FirstSample)
                    {
                        for (int chan = 0; chan < ChannelCount; chan++)
                        {
                            renders[chan].firstSample = curSample;
                            renders[chan].sampleCount = 1;
                            renders[chan].value = visibleChannels[chan].Samples[curSample];
                        }
                    }
                    else
                    {
                        for (int chan = 0; chan < ChannelCount; chan++)
                        {
                            if (renders[chan].value != visibleChannels[chan].Samples[curSample])
                            {
                                double yHi = chan * channelHeight + margin;
                                double yLo = yHi + channelHeight - margin * 2;

                                double xStart = (renders[chan].firstSample - FirstSample) * sampleWidth;
                                double xEnd = renders[chan].sampleCount * sampleWidth + xStart;

                                var pen = GraphicObjectsCache.GetPen(AnalyzerColors.GetChannelColor(visibleChannels[chan]), 2);

                                if (renders[chan].value != 0)
                                    context.DrawLine(pen, new Point(xStart, yHi), new Point(xEnd, yHi));
                                else
                                    context.DrawLine(pen, new Point(xStart, yLo), new Point(xEnd, yLo));


                                context.DrawLine(pen, new Point(xEnd, yHi), new Point(xEnd, yLo));

                                renders[chan].firstSample = curSample;
                                renders[chan].sampleCount = 1;
                                renders[chan].value = visibleChannels[chan].Samples[curSample];
                            }
                            else
                            {
                                renders[chan].sampleCount++;
                            }
                        }
                    }
                }

                for (int chan = 0; chan < ChannelCount; chan++)
                {
                    double yHi = chan * channelHeight + margin;
                    double yLo = yHi + channelHeight - margin * 2;

                    double xStart = (renders[chan].firstSample - FirstSample) * sampleWidth;
                    double xEnd = renders[chan].sampleCount * sampleWidth + xStart;

                    var pen = GraphicObjectsCache.GetPen(AnalyzerColors.GetChannelColor(visibleChannels[chan]), 2);

                    if (renders[chan].value != 0)
                        context.DrawLine(pen, new Point(xStart, yHi), new Point(xEnd, yHi));
                    else
                        context.DrawLine(pen, new Point(xStart, yLo), new Point(xEnd, yLo));
                }

                if (IsUserMarker(lastSample))
                {
                    double lineX = (lastSample - FirstSample) * sampleWidth;
                    context.DrawLine(GraphicObjectsCache.GetPen(AnalyzerColors.UserLineColor, 2, DashStyle.DashDot), new Point(lineX, 0), new Point(lineX, thisBounds.Height));
                }

                DrawMarkerSpan(context, sampleWidth, thisBounds.Width);

                if (hoverInterval != null && hoverChannel >= 0 && hoverChannel < ChannelCount)
                    DrawEdgeSpan(context, hoverInterval, hoverChannel, visibleChannels[hoverChannel].Samples.Length, channelHeight, sampleWidth, thisBounds.Width);
            }
        }

        //Draws a <---> span between the edges that delimit an interval, with its state and duration
        private void DrawEdgeSpan(DrawingContext context, interval span, int chan, int totalSamples, double channelHeight, double sampleWidth, double width)
        {
            double x1 = (span.start - FirstSample) * sampleWidth;
            double x2 = (span.end - FirstSample) * sampleWidth;

            if (x2 < 0 || x1 > width)
                return;

            //Only draw an arrow head where a real edge is visible, open ends continue past the capture/view limit
            bool leftEdge = span.start > 0 && x1 >= 0;
            bool rightEdge = span.end < totalSamples && x2 <= width;

            double left = Math.Max(x1, 0);
            double right = Math.Min(x2, width);
            double y = chan * channelHeight + channelHeight / 2;
            DrawSpanArrow(context, left, right, y, leftEdge, rightEdge);

            string label = $"{(span.value ? "High" : "Low")} {span.duration.ToSmallTime()} ({span.end - span.start})";

            if (hoverInfo != null)
                label += "\n" + hoverInfo;
            DrawSpanLabel(context, label, left, right, y, chan * channelHeight + 2, width, true);
        }

        //Draws a <---> line between left and right, with an end tick and arrow head at the ends that are real edges
        private void DrawSpanArrow(DrawingContext context, double left, double right, double y, bool leftEnd, bool rightEnd)
        {
            bool heads = right - left > 16;

            foreach (var pen in new[] { GraphicObjectsCache.GetPen(Color.FromArgb(200, 0, 0, 0), 4), GraphicObjectsCache.GetPen(Colors.White, 2) })
            {
                context.DrawLine(pen, new Point(left, y), new Point(right, y));

                if (leftEnd)
                {
                    context.DrawLine(pen, new Point(left, y - 8), new Point(left, y + 8));

                    if (heads)
                    {
                        context.DrawLine(pen, new Point(left, y), new Point(left + 7, y - 4));
                        context.DrawLine(pen, new Point(left, y), new Point(left + 7, y + 4));
                    }
                }

                if (rightEnd)
                {
                    context.DrawLine(pen, new Point(right, y - 8), new Point(right, y + 8));

                    if (heads)
                    {
                        context.DrawLine(pen, new Point(right, y), new Point(right - 7, y - 4));
                        context.DrawLine(pen, new Point(right, y), new Point(right - 7, y + 4));
                    }
                }
            }
        }

        //Draws a text box centered on the span, above or below the given line
        private void DrawSpanLabel(DrawingContext context, string label, double left, double right, double y, double minY, double width, bool above)
        {
            var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 12, GraphicObjectsCache.GetBrush(Colors.White));

            double textX = Math.Clamp((left + right) / 2 - text.Width / 2, 4, Math.Max(4, width - text.Width - 4));
            double textY = above ? Math.Max(minY, y - 12 - text.Height) : y + 8;

            context.FillRectangle(GraphicObjectsCache.GetBrush(Color.FromArgb(220, 20, 20, 20)), new Rect(textX - 3, textY - 1, text.Width + 6, text.Height + 2));
            context.DrawText(text, new Point(textX, textY));
        }

        //Draws the time between the two user markers at the top of the viewer
        private void DrawMarkerSpan(DrawingContext context, double sampleWidth, double width)
        {
            if (UserMarker == null || SecondMarker == null || UserMarker == SecondMarker)
                return;

            int first = Math.Min(UserMarker.Value, SecondMarker.Value);
            int last = Math.Max(UserMarker.Value, SecondMarker.Value);

            double x1 = (first - FirstSample) * sampleWidth;
            double x2 = (last - FirstSample) * sampleWidth;

            if (x2 < 0 || x1 > width)
                return;

            double left = Math.Max(x1, 0);
            double right = Math.Min(x2, width);
            double y = 10;

            DrawSpanArrow(context, left, right, y, x1 >= 0, x2 <= width);

            int samples = last - first;
            double time = samples / (double)sampleFrequency;

            DrawSpanLabel(context, $"Δt {time.ToSmallTime()} ({samples} samples)   1/Δt {(1 / time).ToLargeFrequency()}", left, right, y, 0, width, false);
        }

        //Estimates the frequency of the clock-like signal around an interval using consecutive cycles of similar period.
        //The first and last intervals are skipped, as one of their edges lies outside the capture.
        private string? MeasureClock(interval[] list, int index)
        {
            if (index < 0)
                return null;

            //A cycle is two consecutive intervals (high+low or low+high), starting at cycle
            int cycle = index;

            if (cycle + 1 > list.Length - 2)
                cycle--;

            if (cycle < 1)
                return null;

            int CycleLength(int c) => list[c + 1].end - list[c].start;

            //Cycles joining two bursts are not a real period, do not measure across burst boundaries
            bool CrossesBurst(int c) => Bursts != null && Bursts.Any(b => b > list[c].start && b < list[c + 1].end);

            if (CrossesBurst(cycle))
                return null;

            double reference = CycleLength(cycle);
            double tolerance = Math.Max(reference * 0.1, 1.0);
            bool Similar(int c) => !CrossesBurst(c) && Math.Abs(CycleLength(c) - reference) <= tolerance;

            int first = cycle;
            while (first - 2 >= 1 && Similar(first - 2))
                first -= 2;

            int last = cycle;
            while (last + 3 <= list.Length - 2 && Similar(last + 2))
                last += 2;

            int count = (last - first) / 2 + 1;

            //A single cycle says nothing about a clock, show the frequency only when the period repeats
            if (count < 2)
                return null;
            double span = list[last + 1].end - list[first].start;
            double period = span / count;

            double highSamples = 0;
            for (int c = first; c <= last; c += 2)
                highSamples += list[c].value ? list[c].end - list[c].start : list[c + 1].end - list[c + 1].start;

            double frequency = sampleFrequency / period;
            double duty = highSamples / span * 100;

            return $"f ≈ {frequency.ToLargeFrequency()}  T {(period / sampleFrequency).ToSmallTime()}  duty {duty:0}%  ({count} cycles)";
        }

        struct channelRenderStatus
        {
            public int firstSample;
            public int sampleCount;
            public byte value;
        }

        class interval
        {
            public bool value;
            public int start;
            public int end;
            public double duration;
        }
        
    }
}
