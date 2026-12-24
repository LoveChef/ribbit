// The frosted panel, the status pill and the click ripple.
import SwiftUI

extension Color {
    static let pond = Color(red: 0.42, green: 0.90, blue: 0.56)
    static let night = Color(red: 0.055, green: 0.063, blue: 0.098)
}

struct ChatView: View {
    @ObservedObject var model: Model
    /// Offscreen rendering cannot blur, so snapshots use a solid background.
    var opaque = false
    @FocusState private var focused: Bool

    private var setupVisible: Bool { !model.hasKey || model.showSetup }

    var body: some View {
        VStack(spacing: 0) {
            header
            if setupVisible { setup } else { conversation; composer }
        }
        .frame(width: 380, height: 500)
        .background {
            if opaque { Color.night } else { Rectangle().fill(.ultraThinMaterial).overlay(Color.night.opacity(0.62)) }
        }
        .foregroundStyle(.white)
        .clipShape(RoundedRectangle(cornerRadius: 24, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 24, style: .continuous)
            .strokeBorder(LinearGradient(colors: [.white.opacity(0.28), .white.opacity(0.06)], startPoint: .top, endPoint: .bottom)))
        .environment(\.colorScheme, .dark)
        .tint(.pond)
        .onChange(of: model.focusRequest) { _, _ in focused = true }
    }

    private func icon(_ name: String, _ help: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: name).font(.system(size: 12, weight: .semibold)).frame(width: 26, height: 26)
                .background(.white.opacity(0.08), in: Circle())
        }
        .buttonStyle(.plain).help(help).accessibilityLabel(help)
    }

    private var header: some View {
        HStack(spacing: 8) {
            Circle().fill(model.busy ? Color.orange : Color.pond).frame(width: 8, height: 8)
            Text("Ribbit").font(.system(size: 15, weight: .semibold, design: .rounded))
            Text(model.busy ? model.status : L("Ready", "Redo")).font(.system(size: 12)).foregroundStyle(.secondary).lineLimit(1)
            Spacer()
            Menu {
                Picker(L("Model", "Modell"), selection: $model.modelID) {
                    Text(L("Opus 5.6 (smartest)", "Opus 5.6 (smartast)")).tag("claude-opus-5-6")
                    Text(L("Sonnet 5.6 (faster, cheaper)", "Sonnet 5.6 (snabbare, billigare)")).tag("claude-sonnet-5-6")
                }
                Picker(L("Effort", "Tankedjup"), selection: $model.effort) {
                    Text(L("Fast", "Snabb")).tag("low")
                    Text(L("Balanced", "Normal")).tag("medium")
                    Text(L("Thorough", "Noggrann")).tag("high")
                }
                Button(L("Setup and permissions…", "Inställningar och behörigheter…")) { model.showSetup = true }
            } label: { Image(systemName: "slider.horizontal.3") }
                .menuStyle(.borderlessButton).menuIndicator(.hidden).fixedSize()
            icon("square.and.pencil", L("New chat", "Ny chatt")) { model.newChat() }
            icon("xmark", L("Close", "Stäng")) { model.onClose?() }
        }
        .padding(.horizontal, 16).padding(.vertical, 14)
    }

    private var suggestions: [String] {
        [L("What's on my screen?", "Vad finns på min skärm?"),
         L("Open Notes and write a shopping list", "Öppna Anteckningar och skriv en inköpslista"),
         L("Turn on dark mode", "Slå på mörkt läge")]
    }

    private var conversation: some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    if model.lines.isEmpty {
                        VStack(spacing: 8) {
                            Text(L("What should I do?", "Vad ska jag göra?"))
                                .font(.system(size: 22, weight: .semibold, design: .rounded))
                                .padding(.top, 70).padding(.bottom, 10)
                            ForEach(suggestions, id: \.self) { s in
                                Button { model.draft = s; model.submit() } label: {
                                    Text(s).font(.system(size: 13)).padding(.horizontal, 14).padding(.vertical, 8)
                                        .background(.white.opacity(0.08), in: Capsule())
                                }
                                .buttonStyle(.plain)
                            }
                            Text(L("⌥Space open · ⌥⇧Space talk · Esc Esc stop", "⌥Mellanslag öppna · ⌥⇧Mellanslag prata · Esc Esc stoppa"))
                                .font(.system(size: 11)).foregroundStyle(.secondary).padding(.top, 14)
                        }
                        .frame(maxWidth: .infinity)
                    }
                    ForEach(model.lines) { line in
                        if line.mine {
                            HStack {
                                Spacer(minLength: 50)
                                Text(line.text).padding(.horizontal, 13).padding(.vertical, 8)
                                    .background(Color.pond.opacity(0.22), in: RoundedRectangle(cornerRadius: 16, style: .continuous))
                            }
                        } else {
                            Text(formatted(line.text)).frame(maxWidth: .infinity, alignment: .leading)
                        }
                    }
                    if let task = model.pending {
                        VStack(alignment: .leading, spacing: 8) {
                            Text(L("Let Ribbit control your mouse and keyboard for this?", "Får Ribbit styra mus och tangentbord för det här?")).fontWeight(.semibold)
                            Text(task).foregroundStyle(.secondary).lineLimit(3)
                            HStack {
                                Button(L("Allow", "Tillåt")) { model.answer(true) }.buttonStyle(.borderedProminent)
                                Button(L("Don't allow", "Nej")) { model.answer(false) }
                            }
                        }
                        .padding(14).frame(maxWidth: .infinity, alignment: .leading)
                        .background(.white.opacity(0.09), in: RoundedRectangle(cornerRadius: 16, style: .continuous))
                    }
                    Color.clear.frame(height: 1).id("end")
                }
                .textSelection(.enabled)
                .font(.system(size: 13.5))
                .padding(.horizontal, 16)
            }
            .onChange(of: model.lines.count) { _, _ in proxy.scrollTo("end") }
            .onChange(of: model.pending) { _, _ in proxy.scrollTo("end") }
        }
    }

    private var composer: some View {
        HStack(alignment: .bottom, spacing: 8) {
            TextField(model.listening ? L("Listening…", "Lyssnar…") : L("Ask Ribbit…", "Fråga Ribbit…"), text: $model.draft, axis: .vertical)
                .textFieldStyle(.plain).lineLimit(1...5).focused($focused)
                .font(.system(size: 14)).padding(.vertical, 5)
                .onSubmit { model.submit() }
            icon(model.listening ? "waveform" : "mic.fill", L("Talk", "Prata")) { model.toggleVoice() }
            Button { model.busy ? model.stop() : model.submit() } label: {
                Image(systemName: model.busy ? "stop.fill" : "arrow.up")
                    .font(.system(size: 12, weight: .bold)).foregroundStyle(Color.night)
                    .frame(width: 26, height: 26).background(Color.pond, in: Circle())
            }
            .buttonStyle(.plain).accessibilityLabel(model.busy ? L("Stop", "Stoppa") : L("Send", "Skicka"))
        }
        .padding(.leading, 16).padding(.trailing, 8).padding(.vertical, 8)
        .background(.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 22, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 22, style: .continuous).strokeBorder(.white.opacity(0.12)))
        .padding(12)
    }

    private func step(_ done: Bool, _ title: String, _ detail: String, _ action: String, _ run: @escaping () -> Void) -> some View {
        HStack(alignment: .top, spacing: 10) {
            Image(systemName: done ? "checkmark.circle.fill" : "circle").foregroundStyle(done ? Color.pond : .secondary)
            VStack(alignment: .leading, spacing: 3) {
                Text(title).font(.system(size: 13.5, weight: .semibold))
                Text(detail).font(.system(size: 11.5)).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            }
            Spacer()
            if !done { Button(action, action: run).controlSize(.small) }
        }
        .padding(12).background(.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 14, style: .continuous))
    }

    private var setup: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text(L("Set up Ribbit", "Kom igång med Ribbit")).font(.system(size: 22, weight: .semibold, design: .rounded))
            VStack(alignment: .leading, spacing: 6) {
                Text(L("Anthropic API key from platform.claude.com. Stored in your Keychain, billed per use.",
                       "API-nyckel från platform.claude.com. Sparas i Nyckelring, betalas per användning."))
                    .font(.system(size: 11.5)).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                HStack {
                    SecureField(model.hasKey ? L("Key saved", "Nyckel sparad") : "sk-ant-…", text: $model.keyDraft)
                        .textFieldStyle(.roundedBorder).onSubmit { model.saveKey() }
                    Button(L("Save", "Spara")) { model.saveKey() }.controlSize(.small)
                }
            }
            step(model.canSee, L("Screen Recording", "Skärminspelning"),
                 L("So Ribbit can see the screen. Restart the app after enabling.", "Så att Ribbit kan se skärmen. Starta om appen efteråt."),
                 L("Enable", "Slå på")) { model.requestScreen() }
            step(model.canControl, L("Accessibility", "Hjälpmedel"),
                 L("So Ribbit can click and type, after you say yes.", "Så att Ribbit kan klicka och skriva, efter ditt ja."),
                 L("Enable", "Slå på")) { model.requestControl() }
            Text(L("Screenshots and messages are sent to Anthropic with your key.", "Skärmbilder och meddelanden skickas till Anthropic med din nyckel."))
                .font(.system(size: 11)).foregroundStyle(.secondary)
            Spacer()
            Button(L("Continue", "Fortsätt")) { model.showSetup = false }
                .buttonStyle(.borderedProminent).controlSize(.large).disabled(!model.hasKey)
                .frame(maxWidth: .infinity)
        }
        .padding(.horizontal, 16).padding(.bottom, 16)
    }
}

/// Small status pill next to the orb while the panel is out of the way.
struct Pill: View {
    @ObservedObject var model: Model
    var body: some View {
        VStack(spacing: 2) {
            Text(model.status).font(.system(size: 12, weight: .semibold))
            Text(L("Esc Esc to stop", "Esc Esc stoppar")).font(.system(size: 10)).foregroundStyle(.white.opacity(0.6))
        }
        .foregroundStyle(.white)
        .padding(.horizontal, 14).padding(.vertical, 7)
        .background(Color.night.opacity(0.88), in: Capsule())
        .overlay(Capsule().strokeBorder(.white.opacity(0.16)))
        .frame(width: 210, height: 48)
    }
}

/// Shows where Ribbit is about to click.
struct Ripple: View {
    @State private var grown = false
    var body: some View {
        Circle().strokeBorder(Color.pond, lineWidth: 3)
            .background(Circle().fill(Color.pond.opacity(0.22)))
            .scaleEffect(grown ? 1 : 0.25).opacity(grown ? 0 : 1)
            .frame(width: 64, height: 64)
            .onAppear { withAnimation(.easeOut(duration: 0.55)) { grown = true } }
    }
}

/// Markdown without links: a reply must never hide an address behind clickable text.
private func formatted(_ text: String) -> AttributedString {
    var result = (try? AttributedString(markdown: text, options: .init(interpretedSyntax: .inlineOnlyPreservingWhitespace))) ?? AttributedString(text)
    let links = result.runs.filter { $0.link != nil }.map { ($0.range, $0.link!) }
    for (range, url) in links.reversed() {
        result[range].link = nil
        if String(result[range].characters) != url.absoluteString {
            result.insert(AttributedString(" (\(url.absoluteString))"), at: range.upperBound)
        }
    }
    return result
}
