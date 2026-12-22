using NAudio.Wave;
using RomExtractor.Core;

namespace RomSoundTest;

// Sound test for the audio decoded from the user's own Contra ROM: pick a sound ID, hear it, mute channels, save a WAV.
sealed class MainForm : Form {
    static readonly string RomDataDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Contravania", "RomData");
    static readonly string[] ChannelNames = { "Pulse 1", "Pulse 2", "Triangle", "Noise", "DMC" };

    readonly Label romLabel = new() { AutoSize = true };
    readonly ListView list = new() { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
    readonly Button openButton = new() { Text = "Open ROM...", AutoSize = true };
    readonly Button playButton = new() { Text = "Play", AutoSize = true, Enabled = false };
    readonly Button stopButton = new() { Text = "Stop", AutoSize = true, Enabled = false };
    readonly Button saveButton = new() { Text = "Save WAV...", AutoSize = true, Enabled = false };
    readonly Button overlayButton = new() { Text = "Play on top", AutoSize = true, Enabled = false };
    readonly CheckBox liveBox = new() { Text = "Live (run the game's sound driver in real time)", Checked = true, AutoSize = true };
    readonly CheckBox[] channelBoxes = new CheckBox[Apu.ChannelCount];
    readonly Label status = new() { AutoSize = true, Text = "Open a Contra (USA) ROM to begin." };

    byte[] prg;
    readonly Dictionary<int, SoundRecording> recordings = new();
    readonly Dictionary<(int id, int mask), short[]> rendered = new();
    WaveOut output;
    LiveSoundPlayer live;
    bool busy;

    public MainForm() {
        Text = "Contra ROM Sound Test";
        Width = 760;
        Height = 640;

        list.Columns.Add("ID", 60);
        list.Columns.Add("Type", 110);
        list.Columns.Add("Length", 80);
        list.Columns.Add("Loops", 60);
        list.Dock = DockStyle.Fill;
        list.SelectedIndexChanged += (_, _) => UpdateButtons();
        list.DoubleClick += async (_, _) => await PlaySelected();

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        top.Controls.AddRange(new Control[] { openButton, romLabel });

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6), WrapContents = true };
        bottom.Controls.AddRange(new Control[] { playButton, overlayButton, stopButton, saveButton, liveBox });
        for (int i = 0; i < channelBoxes.Length; i++) {
            channelBoxes[i] = new CheckBox { Text = ChannelNames[i], Checked = true, AutoSize = true };
            channelBoxes[i].CheckedChanged += async (_, _) => {
                if (live != null) live.ChannelMask = ChannelMask;
                else if (output != null) await PlaySelected();
            };
            bottom.Controls.Add(channelBoxes[i]);
        }

        var statusBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6) };
        statusBar.Controls.Add(status);

        Controls.Add(list);
        Controls.Add(top);
        Controls.Add(statusBar);
        Controls.Add(bottom);

        openButton.Click += (_, _) => PickRom();
        playButton.Click += async (_, _) => await PlaySelected();
        stopButton.Click += (_, _) => StopPlayback();
        overlayButton.Click += (_, _) => { if (live != null && SelectedId is int id) { live.Play(id); status.Text = $"Also playing {id:X2} on top"; } };
        saveButton.Click += async (_, _) => await SaveSelected();

        Load += (_, _) => {
            string remembered = RomAssetGenerator.ReadRememberedRomPath(RomDataDirectory);
            if (remembered != null && File.Exists(remembered)) LoadRom(remembered);
        };
        FormClosing += (_, _) => StopPlayback();
    }

    int ChannelMask {
        get {
            int mask = 0;
            for (int i = 0; i < channelBoxes.Length; i++) if (channelBoxes[i].Checked) mask |= 1 << i;
            return mask;
        }
    }

    int? SelectedId => list.SelectedItems.Count == 0 ? null : (int)list.SelectedItems[0].Tag;

    void UpdateButtons() {
        bool ready = prg != null && SelectedId != null && !busy;
        playButton.Enabled = ready;
        saveButton.Enabled = ready;
        stopButton.Enabled = output != null;
        overlayButton.Enabled = live != null && SelectedId != null;
    }

    void PickRom() {
        using var dialog = new OpenFileDialog { Title = "Open Contra (USA) ROM", Filter = "NES ROMs (*.nes)|*.nes|All files (*.*)|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK) LoadRom(dialog.FileName);
    }

    void LoadRom(string path) {
        try {
            prg = RomAssetGenerator.LoadPrgRom(path);
        } catch (Exception ex) {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        StopPlayback();
        recordings.Clear();
        rendered.Clear();
        romLabel.Text = path;
        status.Text = "Reading sounds from the game's sound driver...";
        list.Items.Clear();
        UpdateButtons();
        FillList();
    }

    async void FillList() {
        busy = true;
        byte[] rom = prg;
        var recs = await Task.Run(() => Enumerable.Range(2, 0x58).Select(id => SoundDriver.Record(rom, id)).ToList());
        busy = false;
        if (rom != prg) return;

        foreach (var rec in recs) {
            recordings[rec.Id] = rec;
            double seconds = rec.FrameCount / 60.0988;
            string type = rec.Loops ? "Music (loops)" : rec.FrameCount >= 150 ? "Jingle / long" : "Sound effect";
            var item = new ListViewItem(new[] { rec.Id.ToString("X2"), type, $"{seconds:F1} s", rec.Loops ? "yes" : "" }) { Tag = rec.Id };
            list.Items.Add(item);
        }
        status.Text = $"{recs.Count} sound IDs. Double-click one to play it.";
        UpdateButtons();
    }

    async Task<short[]> RenderAsync(int id) {
        int mask = ChannelMask;
        if (rendered.TryGetValue((id, mask), out var cached)) return cached;
        var rec = recordings[id];
        byte[] rom = prg;
        busy = true;
        UpdateButtons();
        status.Text = $"Rendering {id:X2}...";
        try {
            var pcm = await Task.Run(() => Apu.Render(rom, rec, mask));
            rendered[(id, mask)] = pcm;
            return pcm;
        } finally {
            busy = false;
        }
    }

    async Task PlaySelected() {
        if (SelectedId is not int id || busy) return;
        StopPlayback();
        if (liveBox.Checked) {
            PlayLive(id);
            return;
        }
        var pcm = await RenderAsync(id);
        var rec = recordings[id];
        int loopStart = rec.Loops ? (int)(rec.LoopStartFrame * Apu.SampleRate / 60.0988) : -1;

        output = new WaveOut();
        output.Init(new LoopingPcmProvider(pcm, loopStart));
        output.PlaybackStopped += (_, _) => { if (IsHandleCreated) BeginInvoke(() => { stopButton.Enabled = output != null; }); };
        output.Play();
        status.Text = rec.Loops ? $"Playing {id:X2} (loops from {rec.LoopStartFrame / 60.0988:F1} s)" : $"Playing {id:X2}";
        UpdateButtons();
    }

    void PlayLive(int id) {
        live = new LiveSoundPlayer(prg) { ChannelMask = ChannelMask };
        live.Play(id);
        output = new WaveOut();
        output.Init(new LivePcmProvider(live));
        output.Play();
        status.Text = $"Playing {id:X2} live";
        UpdateButtons();
    }

    void StopPlayback() {
        output?.Dispose();
        output = null;
        live = null;
        UpdateButtons();
    }

    async Task SaveSelected() {
        if (SelectedId is not int id || busy) return;
        using var dialog = new SaveFileDialog { Filter = "WAV audio (*.wav)|*.wav", FileName = $"contra-sound-{id:X2}.wav" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var pcm = await RenderAsync(id);
        WavWriter.Save(dialog.FileName, pcm);
        status.Text = $"Saved {dialog.FileName}";
        UpdateButtons();
    }
}
