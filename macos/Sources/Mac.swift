// Screen capture, mouse/keyboard control and Keychain.
import AppKit
import ScreenCaptureKit
import Security

/// Two UI languages: Swedish for Swedish systems, English for everyone else.
let isSwedish = Locale.preferredLanguages.first?.hasPrefix("sv") ?? false
func L(_ en: String, _ sv: String) -> String { isSwedish ? sv : en }

/// Stamped on every event Ribbit posts, so the user's own input can be told apart.
let syntheticMarker: Int64 = 0x4B564143

enum ControlError: LocalizedError {
    case message(String)
    var errorDescription: String? { if case .message(let m) = self { return m }; return nil }
}

protocol Computer {
    /// Lets go of every button and key this computer is still holding.
    func releaseAll()
    /// Runs one computer-toolset member. Returns tool_result content blocks.
    func run(_ name: String, _ input: [String: Any]) async throws -> [[String: Any]]
}

func textBlock(_ s: String) -> [String: Any] { ["type": "text", "text": s] }

final class MacComputer: Computer {
    /// Screenshot pixels -> screen points.
    private var scale: CGFloat = 1
    private let source: CGEventSource? = {
        let s = CGEventSource(stateID: .combinedSessionState)
        s?.userData = syntheticMarker
        return s
    }()
    /// Where a click or scroll lands, in global top-left coordinates.
    var onPointer: ((CGPoint) -> Void)?

    private func capture(native: Bool) async throws -> CGImage {
        guard CGPreflightScreenCaptureAccess() else {
            CGRequestScreenCaptureAccess()
            throw ControlError.message(L("Screen Recording permission is missing. Enable Ribbit in System Settings > Privacy & Security > Screen & System Audio Recording, then restart it.", "Saknar behörighet för skärminspelning. Slå på Ribbit i Systeminställningar > Integritet och säkerhet > Skärminspelning och starta om appen."))
        }
        let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
        guard let display = content.displays.first(where: { $0.displayID == CGMainDisplayID() }) ?? content.displays.first else {
            throw ControlError.message(L("No display found.", "Hittar ingen skärm."))
        }
        let mine = content.applications.filter { $0.processID == ProcessInfo.processInfo.processIdentifier }
        let filter = SCContentFilter(display: display, excludingApplications: mine, exceptingWindows: [])
        let config = SCStreamConfiguration()
        let fit = min(1, 1440 / CGFloat(max(display.width, display.height)))
        let factor = native ? CGFloat(filter.pointPixelScale) : fit
        config.width = Int(CGFloat(display.width) * factor)
        config.height = Int(CGFloat(display.height) * factor)
        config.showsCursor = true
        scale = 1 / fit
        return try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: config)
    }

    private func imageBlock(_ image: CGImage) throws -> [String: Any] {
        guard let data = NSBitmapImageRep(cgImage: image).representation(using: .jpeg, properties: [.compressionFactor: 0.8]) else {
            throw ControlError.message(L("Could not encode the screenshot.", "Kunde inte koda skärmbilden."))
        }
        return ["type": "image", "source": ["type": "base64", "media_type": "image/jpeg", "data": data.base64EncodedString()]]
    }

    private func point(_ value: Any?) -> CGPoint? {
        guard let a = value as? [NSNumber], a.count == 2 else { return nil }
        return CGPoint(x: CGFloat(a[0].doubleValue) * scale, y: CGFloat(a[1].doubleValue) * scale)
    }

    private let lock = NSLock()
    private var leftHeld = false
    private var heldKey: (CGKeyCode, CGEventFlags)?

    func releaseAll() {
        lock.lock()
        let (button, held) = (leftHeld, heldKey)
        leftHeld = false
        heldKey = nil
        lock.unlock()
        if button { mouse(.leftMouseUp, cursor) }
        if let (code, f) = held { key(code, f, down: false) }
    }

    private func hold(button: Bool? = nil, key: (CGKeyCode, CGEventFlags)? = nil) {
        lock.lock()
        defer { lock.unlock() }
        if let button { leftHeld = button }
        if let key { heldKey = key }
    }

    private var cursor: CGPoint { CGEvent(source: nil)?.location ?? .zero }

    private func mouse(_ type: CGEventType, _ p: CGPoint, _ button: CGMouseButton = .left, clicks: Int64 = 1, flags: CGEventFlags = []) {
        let e = CGEvent(mouseEventSource: source, mouseType: type, mouseCursorPosition: p, mouseButton: button)
        e?.setIntegerValueField(.mouseEventClickState, value: clicks)
        e?.flags = flags
        e?.post(tap: .cghidEventTap)
    }

    private func pause(_ seconds: Double) async throws {
        try await Task.sleep(nanoseconds: UInt64(seconds * 1_000_000_000))
    }

    private static let keyCodes: [String: CGKeyCode] = [
        "a": 0, "s": 1, "d": 2, "f": 3, "h": 4, "g": 5, "z": 6, "x": 7, "c": 8, "v": 9, "b": 11, "q": 12, "w": 13, "e": 14, "r": 15,
        "y": 16, "t": 17, "1": 18, "2": 19, "3": 20, "4": 21, "6": 22, "5": 23, "=": 24, "9": 25, "7": 26, "-": 27, "8": 28, "0": 29,
        "]": 30, "o": 31, "u": 32, "[": 33, "i": 34, "p": 35, "return": 36, "enter": 36, "l": 37, "j": 38, "'": 39, "k": 40, ";": 41,
        "\\": 42, ",": 43, "/": 44, "n": 45, "m": 46, ".": 47, "tab": 48, "space": 49, "`": 50, "backspace": 51, "escape": 53, "esc": 53,
        "f1": 122, "f2": 120, "f3": 99, "f4": 118, "f5": 96, "f6": 97, "f7": 98, "f8": 100, "f9": 101, "f10": 109, "f11": 103, "f12": 111,
        "home": 115, "page_up": 116, "prior": 116, "delete": 117, "end": 119, "page_down": 121, "next": 121,
        "left": 123, "right": 124, "down": 125, "up": 126,
    ]

    /// X11 names, which the model uses in combos such as "cmd+minus".
    private static let aliases = [
        "minus": "-", "equal": "=", "comma": ",", "period": ".", "slash": "/", "backslash": "\\", "semicolon": ";",
        "apostrophe": "'", "grave": "`", "bracketleft": "[", "bracketright": "]", "pageup": "page_up", "pagedown": "page_down",
        "kp_enter": "return",
    ]

    private static func modifier(_ name: String) -> CGEventFlags? {
        switch name {
        case "shift", "shift_l", "shift_r": return .maskShift
        case "ctrl", "control", "control_l", "control_r": return .maskControl
        case "alt", "alt_l", "alt_r", "option": return .maskAlternate
        case "super", "super_l", "super_r", "win", "cmd", "command", "meta": return .maskCommand
        default: return nil
        }
    }

    private func flags(_ value: Any?) -> CGEventFlags {
        var f: CGEventFlags = []
        for part in ((value as? String) ?? "").lowercased().split(separator: "+") {
            if let m = Self.modifier(String(part)) { f.insert(m) }
        }
        return f
    }

    func parseCombo(_ combo: String) throws -> (CGKeyCode, CGEventFlags) {
        var f: CGEventFlags = []
        var code: CGKeyCode?
        for part in combo.lowercased().split(separator: "+").map(String.init) {
            if let m = Self.modifier(part) { f.insert(m) }
            else if part == "plus" { code = Self.keyCodes["="]; f.insert(.maskShift) }
            else if let c = Self.keyCodes[Self.aliases[part] ?? part] { code = c }
            else { throw ControlError.message("Okänd tangent: \(part)") }
        }
        guard let c = code else { throw ControlError.message("Ingen tangent i: \(combo)") }
        return (c, f)
    }

    private func key(_ code: CGKeyCode, _ f: CGEventFlags, down: Bool) {
        let e = CGEvent(keyboardEventSource: source, virtualKey: code, keyDown: down)
        e?.flags = f
        e?.post(tap: .cghidEventTap)
    }

    func run(_ name: String, _ input: [String: Any]) async throws -> [[String: Any]] {
        if name == "screenshot" { return [try imageBlock(try await capture(native: false))] }
        if name == "zoom" {
            guard let r = input["region"] as? [NSNumber], r.count == 4 else { throw ControlError.message("region saknas") }
            let full = try await capture(native: true)
            let shotWidth = CGFloat(CGDisplayBounds(CGMainDisplayID()).width) / scale
            let k = CGFloat(full.width) / shotWidth
            let v = r.map { CGFloat($0.doubleValue) * k }
            guard var crop = full.cropping(to: CGRect(x: v[0], y: v[1], width: v[2] - v[0], height: v[3] - v[1])) else {
                throw ControlError.message("Ogiltig region")
            }
            let fit = 1440 / CGFloat(max(crop.width, crop.height))
            if fit < 1, let ctx = CGContext(data: nil, width: Int(CGFloat(crop.width) * fit), height: Int(CGFloat(crop.height) * fit),
                                            bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(),
                                            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) {
                ctx.interpolationQuality = .high
                ctx.draw(crop, in: CGRect(x: 0, y: 0, width: ctx.width, height: ctx.height))
                crop = ctx.makeImage() ?? crop
            }
            return [try imageBlock(crop)]
        }
        if name == "cursor_position" { return [textBlock("X=\(Int(cursor.x / scale)), Y=\(Int(cursor.y / scale))")] }
        if name == "wait" {
            try await pause(min(30, max(0, (input["duration"] as? NSNumber)?.doubleValue ?? 1)))
            return [textBlock("OK")]
        }

        guard AXIsProcessTrustedWithOptions([kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary) else {
            throw ControlError.message(L("Accessibility permission is missing. Enable Ribbit in System Settings > Privacy & Security > Accessibility.", "Saknar behörighet för Hjälpmedel. Slå på Ribbit i Systeminställningar > Integritet och säkerhet > Hjälpmedel."))
        }
        let at = point(input["coordinate"]) ?? cursor
        let mods = flags(input["text"])
        switch name {
        case "left_click", "right_click", "middle_click", "double_click", "triple_click":
            let button: CGMouseButton = name == "right_click" ? .right : name == "middle_click" ? .center : .left
            let down: CGEventType = button == .right ? .rightMouseDown : button == .center ? .otherMouseDown : .leftMouseDown
            let up: CGEventType = button == .right ? .rightMouseUp : button == .center ? .otherMouseUp : .leftMouseUp
            let count = name == "double_click" ? 2 : name == "triple_click" ? 3 : 1
            onPointer?(at)
            mouse(.mouseMoved, at)
            try await pause(0.08)
            for i in 1...count {
                mouse(down, at, button, clicks: Int64(i), flags: mods)
                mouse(up, at, button, clicks: Int64(i), flags: mods)
                try await pause(0.04)
            }
        case "mouse_move": mouse(.mouseMoved, at)
        case "left_mouse_down": hold(button: true); mouse(.leftMouseDown, at)
        case "left_mouse_up": mouse(.leftMouseUp, at); hold(button: false)
        case "left_click_drag":
            guard let from = point(input["start_coordinate"]) else { throw ControlError.message("start_coordinate saknas") }
            mouse(.mouseMoved, from)
            hold(button: true)
            mouse(.leftMouseDown, from, flags: mods)
            defer { releaseAll() }
            for i in 1...20 {
                let t = CGFloat(i) / 20
                mouse(.leftMouseDragged, CGPoint(x: from.x + (at.x - from.x) * t, y: from.y + (at.y - from.y) * t), flags: mods)
                try await pause(0.015)
            }
        case "scroll":
            onPointer?(at)
            mouse(.mouseMoved, at)
            let dir = input["scroll_direction"] as? String ?? "down"
            let lines = Int32(min(50, max(1, (input["scroll_amount"] as? NSNumber)?.intValue ?? 3))) * 3
            let dy: Int32 = dir == "up" ? lines : dir == "down" ? -lines : 0
            let dx: Int32 = dir == "left" ? lines : dir == "right" ? -lines : 0
            let e = CGEvent(scrollWheelEvent2Source: source, units: .line, wheelCount: 2, wheel1: dy, wheel2: dx, wheel3: 0)
            e?.flags = mods
            e?.post(tap: .cghidEventTap)
        case "type":
            for ch in (input["text"] as? String ?? "") {
                try Task.checkCancellation()
                if ch == "\n" { key(36, [], down: true); key(36, [], down: false) }
                else if ch == "\t" { key(48, [], down: true); key(48, [], down: false) }
                else {
                    var utf16 = Array(String(ch).utf16)
                    for isDown in [true, false] {
                        let e = CGEvent(keyboardEventSource: source, virtualKey: 0, keyDown: isDown)
                        e?.flags = []
                        e?.keyboardSetUnicodeString(stringLength: utf16.count, unicodeString: &utf16)
                        e?.post(tap: .cghidEventTap)
                    }
                }
                try await pause(0.008)
            }
        case "key":
            let (code, f) = try parseCombo(input["text"] as? String ?? "")
            for _ in 0..<min(100, max(1, (input["repeat"] as? NSNumber)?.intValue ?? 1)) {
                try Task.checkCancellation()
                key(code, f, down: true); key(code, f, down: false)
                try await pause(0.04)
            }
        case "hold_key":
            let combo = input["text"] as? String ?? ""
            let parts = combo.lowercased().split(separator: "+").map(String.init)
            let duration = min(30, max(0, (input["duration"] as? NSNumber)?.doubleValue ?? 1))
            if parts.allSatisfy({ Self.modifier($0) != nil }) {
                throw ControlError.message("Att bara hålla en modifierare stöds inte; använd text på klicket.")
            }
            let (code, f) = try parseCombo(combo)
            hold(key: (code, f))
            key(code, f, down: true)
            defer { releaseAll() }
            try await pause(duration)
        default:
            throw ControlError.message("Okänd åtgärd: \(name)")
        }
        try await pause(0.25)
        return [textBlock("OK")]
    }
}

enum Keychain {
    private static var query: [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: "Ribbit", kSecAttrAccount as String: "anthropic-api-key"]
    }
    static func load() -> String? {
        var q = query
        q[kSecReturnData as String] = true
        var out: AnyObject?
        guard SecItemCopyMatching(q as CFDictionary, &out) == errSecSuccess, let d = out as? Data else { return nil }
        return String(data: d, encoding: .utf8)
    }
    static func save(_ key: String) -> Bool {
        SecItemDelete(query as CFDictionary)
        var q = query
        q[kSecValueData as String] = Data(key.utf8)
        return SecItemAdd(q as CFDictionary, nil) == errSecSuccess
    }
}
