// App shell: floating windows, hotkeys, menu bar, voice and the stop controls.
import AppKit
import SwiftUI
import Combine
import Speech
import AVFoundation
import Carbon.HIToolbox

struct Line: Identifiable { let id = UUID(); let text: String; let mine: Bool }

@MainActor
final class Model: ObservableObject {
    @Published var lines: [Line] = []
    @Published var draft = ""
    @Published var keyDraft = ""
    @Published var busy = false
    @Published var status = ""
    @Published var listening = false
    @Published var hasKey = Keychain.load() != nil
    @Published var showSetup = false
    @Published var canSee = CGPreflightScreenCaptureAccess()
    @Published var canControl = AXIsProcessTrusted()
    @Published var pending: String?
    @Published var focusRequest = 0
    @Published var modelID = UserDefaults.standard.string(forKey: "model") ?? "claude-opus-5-6" { didSet { UserDefaults.standard.set(modelID, forKey: "model") } }
    @Published var effort = UserDefaults.standard.string(forKey: "effort") ?? "medium" { didSet { UserDefaults.standard.set(effort, forKey: "effort") } }
    /// Orb animation state.
    @Published var mood = "vilar" { didSet { lastActivity = Date() } }
    private(set) var lastActivity = Date()
    /// True once the user has allowed mouse and keyboard control for the running task.
    private(set) var controlling = false

    var onClose: (() -> Void)?
    var onShow: (() -> Void)?
    var onHide: (() -> Void)?
    var onPointer: ((CGPoint) -> Void)?
    private let computer = MacComputer()
    private lazy var agent = Agent(computer: computer)
    private var task: Task<Void, Never>?
    private var approval: CheckedContinuation<Bool, Never>?
    private let voice = Voice()
    private var silence: Task<Void, Never>?

    init() {
        computer.onPointer = { [weak self] p in Task { @MainActor in self?.onPointer?(p) } }
    }

    func saveKey() {
        let k = keyDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !k.isEmpty, Keychain.save(k) else { return }
        keyDraft = ""
        hasKey = true
    }

    func refreshPermissions() {
        let (see, control) = (CGPreflightScreenCaptureAccess(), AXIsProcessTrusted())
        if see != canSee { canSee = see }
        if control != canControl { canControl = control }
    }

    private func openSettings(_ pane: String) {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?\(pane)") { NSWorkspace.shared.open(url) }
    }
    func requestScreen() {
        CGRequestScreenCaptureAccess()
        openSettings("Privacy_ScreenCapture")
    }
    func requestControl() {
        _ = AXIsProcessTrustedWithOptions([kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary)
        openSettings("Privacy_Accessibility")
    }

    func newChat() {
        guard !busy else { return }
        agent.reset()
        lines = []
        mood = "vilar"
    }

    func submit() {
        let text = draft.trimmingCharacters(in: .whitespacesAndNewlines)
        stopListening()
        guard !text.isEmpty, !busy, let key = Keychain.load() else { return }
        draft = ""
        busy = true
        status = L("Thinking…", "Tänker…")
        mood = "tanker"
        lines.append(Line(text: text, mine: true))
        let events = AgentEvents(
            say: { t in Task { @MainActor in self.lines.append(Line(text: t, mine: false)) } },
            status: { p in Task { @MainActor in self.apply(p) } },
            approve: { t in await self.ask(t) },
            beforeAction: { await self.hideForAction() })
        let (agent, modelID, effort) = (self.agent, self.modelID, self.effort)
        task = Task.detached {
            var failed = false
            do { try await agent.send(text, key: key, model: modelID, effort: effort, events: events) }
            catch is CancellationError {}
            catch let e as URLError where e.code == .cancelled {}
            catch { failed = true; events.say(error.localizedDescription) }
            await self.finish(failed: failed)
        }
    }

    private func apply(_ phase: Phase) {
        guard busy, task?.isCancelled == false else { return }
        switch phase {
        case .thinking: status = L("Thinking…", "Tänker…"); mood = "tanker"
        case .acting(let what): status = what; mood = "arbetar"
        }
    }

    private func finish(failed: Bool) {
        let stopped = task?.isCancelled == true
        busy = false
        controlling = false
        task = nil
        rest(after: failed ? "fel" : stopped ? "vilar" : "klar")
        onShow?()
    }

    /// Shows a result briefly, then goes back to idle.
    private func rest(after state: String) {
        mood = state
        Task {
            try? await Task.sleep(nanoseconds: 4_000_000_000)
            if !busy, !listening, mood == state { mood = "vilar" }
        }
    }

    private func ask(_ text: String) async -> Bool {
        let yes = await withCheckedContinuation { c in
            if Task.isCancelled { c.resume(returning: false); return }
            approval = c
            pending = text
            mood = "fragar"
            onShow?()
        }
        controlling = yes
        return yes
    }

    func answer(_ yes: Bool) {
        pending = nil
        approval?.resume(returning: yes)
        approval = nil
    }

    /// Our panel must not receive the synthetic clicks or keystrokes.
    private func hideForAction() async {
        onHide?()
        try? await Task.sleep(nanoseconds: 200_000_000)
    }

    /// Quitting must not leave a button or key held down.
    func shutDown() {
        task?.cancel()
        computer.releaseAll()
    }

    func stop() {
        guard busy else { stopListening(); if mood == "lyssnar" { mood = "vilar" }; return }
        controlling = false
        task?.cancel()
        answer(false)
        status = L("Stopping…", "Stoppar…")
    }

    private func stopListening() {
        silence?.cancel()
        if listening { voice.stop(); listening = false }
    }

    /// Talk, pause, and it sends itself.
    func toggleVoice() {
        if listening { submit(); if !busy { mood = "vilar" }; return }
        guard !busy else { return }
        listening = true
        mood = "lyssnar"
        voice.start(
            heard: { t in Task { @MainActor in
                guard self.listening else { return }
                self.draft = t
                self.silence?.cancel()
                self.silence = Task {
                    try? await Task.sleep(nanoseconds: 1_600_000_000)
                    if !Task.isCancelled, self.listening { self.submit() }
                }
            } },
            failed: { m in Task { @MainActor in
                self.stopListening()
                self.lines.append(Line(text: m, mine: false))
                self.rest(after: "fel")
                self.onShow?()
            } })
    }
}

final class Voice {
    private let engine = AVAudioEngine()
    private var request: SFSpeechAudioBufferRecognitionRequest?
    private var task: SFSpeechRecognitionTask?
    private var wanted = false

    func start(heard: @escaping (String) -> Void, failed: @escaping (String) -> Void) {
        wanted = true
        SFSpeechRecognizer.requestAuthorization { status in
            AVCaptureDevice.requestAccess(for: .audio) { mic in
                DispatchQueue.main.async {
                    guard self.wanted else { return }
                    guard status == .authorized, mic else {
                        return failed(L("Allow Microphone and Speech Recognition in System Settings.", "Tillåt mikrofon och taligenkänning i Systeminställningar."))
                    }
                    let locale = Locale(identifier: Locale.preferredLanguages.first ?? "en-US")
                    guard let recognizer = SFSpeechRecognizer(locale: locale) ?? SFSpeechRecognizer(locale: Locale(identifier: "en-US")),
                          recognizer.isAvailable else {
                        return failed(L("Speech recognition is not available right now.", "Taligenkänning är inte tillgänglig just nu."))
                    }
                    let request = SFSpeechAudioBufferRecognitionRequest()
                    request.shouldReportPartialResults = true
                    request.requiresOnDeviceRecognition = recognizer.supportsOnDeviceRecognition
                    self.request = request
                    let input = self.engine.inputNode
                    input.removeTap(onBus: 0)
                    let format = input.outputFormat(forBus: 0)
                    guard format.sampleRate > 0 else { return failed(L("No microphone found.", "Hittar ingen mikrofon.")) }
                    input.installTap(onBus: 0, bufferSize: 1024, format: format) { buffer, _ in request.append(buffer) }
                    self.engine.prepare()
                    do { try self.engine.start() } catch { return failed(error.localizedDescription) }
                    self.task = recognizer.recognitionTask(with: request) { result, _ in
                        if let result { heard(result.bestTranscription.formattedString) }
                    }
                }
            }
        }
    }

    func stop() {
        wanted = false
        engine.stop()
        engine.inputNode.removeTap(onBus: 0)
        request?.endAudio()
        task?.cancel()
        task = nil
        request = nil
    }
}

final class FloatingPanel: NSPanel {
    var typing = false
    override var canBecomeKey: Bool { typing }

    convenience init(size: NSSize, content: NSView) {
        self.init(contentRect: NSRect(origin: .zero, size: size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        level = .floating
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        hidesOnDeactivate = false
        isReleasedWhenClosed = false
        contentView = content
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    static var shared: AppDelegate!
    /// Window side; the glass ball fills about two thirds of it.
    private let side: CGFloat = 156
    let model = Model()
    private var orbView: OrbView!
    private var orb: FloatingPanel!
    private var chat: FloatingPanel!
    private var pill: FloatingPanel!
    private var statusItem: NSStatusItem!
    private var timer: Timer?
    private var moodWatch: Any?
    private var monitors: [Any] = []
    private var monitorsTrusted = false
    private var lastEscape = Date.distantPast
    private var travel: (since: Date, distance: CGFloat) = (.distantPast, 0)
    private var lastLook = NSPoint.zero
    private var ticks = 0

    func applicationDidFinishLaunching(_ notification: Notification) {
        orbView = OrbView(side: side)
        orbView.onClick = { [weak self] in self?.toggleChat() }
        orb = FloatingPanel(size: NSSize(width: side, height: side), content: orbView)
        chat = FloatingPanel(size: NSSize(width: 380, height: 500), content: NSHostingView(rootView: ChatView(model: model)))
        chat.typing = true
        chat.hasShadow = true
        pill = FloatingPanel(size: NSSize(width: 210, height: 48), content: NSHostingView(rootView: Pill(model: model)))
        pill.ignoresMouseEvents = true
        if let screen = NSScreen.main?.visibleFrame {
            orb.setFrameOrigin(NSPoint(x: screen.maxX - side - 8, y: screen.minY + 8))
        }
        orb.orderFrontRegardless()

        model.onClose = { [weak self] in self?.chat.orderOut(nil) }
        model.onHide = { [weak self] in self?.hideForAction() }
        model.onShow = { [weak self] in self?.pill.orderOut(nil); self?.showChat() }
        model.onPointer = { [weak self] p in self?.ripple(at: p) }
        moodWatch = model.$mood.removeDuplicates().sink { [weak self] m in self?.orbView.setMood(m) }

        buildMenus()
        registerHotKeys()
        watchInput()
        timer = Timer.scheduledTimer(withTimeInterval: 1.0 / 20, repeats: true) { _ in
            MainActor.assumeIsolated { AppDelegate.shared.tick() }
        }
        if !model.hasKey { showChat() }
    }

    /// Eyes follow the pointer, clicks pass through the empty corners, and Ribbit dozes off.
    private func tick() {
        let mouse = NSEvent.mouseLocation, centre = NSPoint(x: orb.frame.midX, y: orb.frame.midY)
        let dx = mouse.x - centre.x, dy = centre.y - mouse.y
        if NSEvent.pressedMouseButtons == 0 {
            let through = model.controlling || hypot(dx, dy) > side * 0.34
            if orb.ignoresMouseEvents != through { orb.ignoresMouseEvents = through }
        }
        if hypot(mouse.x - lastLook.x, mouse.y - lastLook.y) > 2 { lastLook = mouse; orbView.look(dx, dy) }
        ticks += 1
        if ticks % 20 == 0 {
            model.refreshPermissions()
            // A global monitor installed before Accessibility was granted stays deaf; install it again.
            if model.canControl, !monitorsTrusted { watchInput() }
            if model.mood == "vilar", !chat.isVisible, Date().timeIntervalSince(model.lastActivity) > 180 { model.mood = "sover" }
        }
    }

    private func hideForAction() {
        chat.orderOut(nil)
        let o = orb.frame
        let screen = (orb.screen ?? NSScreen.main)?.visibleFrame ?? .zero
        let x = min(max(o.midX - 105, screen.minX + 8), screen.maxX - 218)
        let y = o.maxY + 48 > screen.maxY ? o.minY - 48 : o.maxY - 8
        pill.setFrameOrigin(NSPoint(x: x, y: y))
        pill.orderFrontRegardless()
    }

    private func ripple(at p: CGPoint) {
        guard let primary = NSScreen.screens.first else { return }
        let w = FloatingPanel(size: NSSize(width: 64, height: 64), content: NSHostingView(rootView: Ripple()))
        w.ignoresMouseEvents = true
        w.setFrameOrigin(NSPoint(x: p.x - 32, y: primary.frame.height - p.y - 32))
        w.orderFrontRegardless()
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.7) { w.close() }
    }

    /// The user always wins: Esc twice, or grabbing the mouse, stops a task that is controlling the Mac.
    private func watchInput() {
        monitors.forEach { NSEvent.removeMonitor($0) }
        monitors = []
        monitorsTrusted = AXIsProcessTrusted()
        let handle: (NSEvent) -> Void = { [weak self] event in
            MainActor.assumeIsolated {
                guard let self, self.model.busy,
                      event.cgEvent?.getIntegerValueField(.eventSourceUserData) != syntheticMarker else { return }
                if event.type == .keyDown {
                    guard event.keyCode == UInt16(kVK_Escape), !event.isARepeat else { return }
                    if Date().timeIntervalSince(self.lastEscape) < 0.6 { self.model.stop() }
                    self.lastEscape = Date()
                } else if self.model.controlling, self.model.pending == nil, !self.chat.isVisible {
                    if Date().timeIntervalSince(self.travel.since) > 0.4 { self.travel = (Date(), 0) }
                    self.travel.distance += abs(event.deltaX) + abs(event.deltaY)
                    if self.travel.distance > 250 {
                        self.model.lines.append(Line(text: L("You moved the mouse, so I stopped.", "Du tog musen, så jag slutade."), mine: false))
                        self.model.stop()
                    }
                }
            }
        }
        if let m = NSEvent.addGlobalMonitorForEvents(matching: [.keyDown, .mouseMoved, .leftMouseDragged, .rightMouseDragged, .otherMouseDragged], handler: handle) { monitors.append(m) }
        if let m = NSEvent.addLocalMonitorForEvents(matching: .keyDown, handler: { handle($0); return $0 }) { monitors.append(m) }
    }

    private func showChat() {
        let o = orb.frame
        let screen = (orb.screen ?? NSScreen.main)?.visibleFrame ?? .zero
        let x = min(max(o.maxX - 380, screen.minX + 8), screen.maxX - 388)
        var y = o.maxY - 8
        if y + 500 > screen.maxY { y = max(screen.minY + 8, o.minY - 492) }
        chat.setFrameOrigin(NSPoint(x: x, y: y))
        chat.makeKeyAndOrderFront(nil)
        if model.mood == "sover" { model.mood = "vilar" }
        model.refreshPermissions()
        model.focusRequest += 1
    }

    @objc func toggleChat() {
        if chat.isVisible { chat.orderOut(nil) } else { showChat() }
    }
    @objc func talk() {
        if !chat.isVisible, !model.busy { showChat() }
        if model.hasKey { model.toggleVoice() }
    }
    @objc func stopTask() { model.stop() }
    @objc func openSetup() { model.showSetup = true; showChat() }
    @objc func toggleOrb() { orb.isVisible ? orb.orderOut(nil) : orb.orderFrontRegardless() }
    @objc func quit() { NSApp.terminate(nil) }

    func applicationWillTerminate(_ notification: Notification) { model.shutDown() }

    private func buildMenus() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        statusItem.button?.title = "🐸"
        statusItem.button?.setAccessibilityLabel("Ribbit")
        let menu = NSMenu()
        for (title, action) in [(L("Open Ribbit  ⌥Space", "Öppna Ribbit  ⌥Mellanslag"), #selector(toggleChat)),
                                (L("Talk  ⌥⇧Space", "Prata  ⌥⇧Mellanslag"), #selector(talk)),
                                (L("Stop  ⌃⌥.", "Stoppa  ⌃⌥."), #selector(stopTask)),
                                (L("Show or hide the orb", "Visa eller göm kulan"), #selector(toggleOrb)),
                                (L("Setup…", "Inställningar…"), #selector(openSetup)),
                                (L("Quit Ribbit", "Avsluta Ribbit"), #selector(quit))] {
            let item = NSMenuItem(title: title, action: action, keyEquivalent: "")
            item.target = self
            menu.addItem(item)
        }
        statusItem.menu = menu

        // Without an Edit menu, Cmd+V does not work in the text fields.
        let main = NSMenu(), edit = NSMenu(title: "Edit")
        edit.addItem(withTitle: "Cut", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        edit.addItem(withTitle: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: "Paste", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: "Select All", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        let holder = NSMenuItem()
        holder.submenu = edit
        main.addItem(holder)
        NSApp.mainMenu = main
    }

    private func registerHotKeys() {
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, event, _ in
            var id = EventHotKeyID()
            GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil,
                              MemoryLayout<EventHotKeyID>.size, nil, &id)
            let which = id.id
            DispatchQueue.main.async {
                let app = AppDelegate.shared!
                which == 1 ? app.toggleChat() : which == 2 ? app.stopTask() : app.talk()
            }
            return noErr
        }, 1, &spec, nil, nil)
        for (id, code, mods) in [(1, kVK_Space, optionKey), (2, kVK_ANSI_Period, optionKey | controlKey), (3, kVK_Space, optionKey | shiftKey)] {
            var ref: EventHotKeyRef?
            let status = RegisterEventHotKey(UInt32(code), UInt32(mods), EventHotKeyID(signature: 0x4B564143, id: UInt32(id)), GetApplicationEventTarget(), 0, &ref)
            if status != noErr {
                let name = ["⌥Space", "⌃⌥.", "⌥⇧Space"][id - 1]
                model.lines.append(Line(text: L("The shortcut \(name) is taken by another app.", "Kortkommandot \(name) används av en annan app."), mine: false))
            }
        }
    }
}

@main
struct Main {
    @MainActor static func main() {
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        let args = CommandLine.arguments
        if args.count >= 3, args[1] == "--iconset" || args[1] == "--snapshot" {
            Task {
                do {
                    if args[1] == "--iconset" { try await Art.iconset(to: args[2]) } else { try await Art.snapshot(to: args[2]) }
                    exit(0)
                } catch {
                    FileHandle.standardError.write(Data("\(error.localizedDescription)\n".utf8))
                    exit(1)
                }
            }
            app.run()
            return
        }
        AppDelegate.shared = AppDelegate()
        app.delegate = AppDelegate.shared
        app.run()
    }
}
