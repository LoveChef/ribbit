// Command-line rendering of the app icon and the README images.
import AppKit
import SwiftUI

@MainActor
enum Art {
    private static func readyOrb() async throws -> OrbView {
        let orb = OrbView(side: 512)
        await withCheckedContinuation { c in orb.onReady = { c.resume() } }
        orb.onReady = nil
        return orb
    }

    private static func write(_ image: CGImage, _ path: String) throws {
        guard let data = NSBitmapImageRep(cgImage: image).representation(using: .png, properties: [:]) else {
            throw ControlError.message("PNG encoding failed")
        }
        try data.write(to: URL(fileURLWithPath: path))
    }

    static func iconset(to dir: String) async throws {
        try FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        let frame = try await readyOrb().render("vilar", pixels: 1560)
        // The sphere has radius 168 in a 520 design; crop to it and keep the usual icon margin.
        let k = CGFloat(frame.width) / 520, r: CGFloat = 171
        guard let ball = frame.cropping(to: CGRect(x: (260 - r) * k, y: (260 - r) * k, width: 2 * r * k, height: 2 * r * k)) else { return }
        for base in [16, 32, 128, 256, 512] {
            for scale in [1, 2] {
                let px = base * scale
                guard let ctx = CGContext(data: nil, width: px, height: px, bitsPerComponent: 8, bytesPerRow: 0,
                                          space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { continue }
                ctx.interpolationQuality = .high
                let rect = CGRect(x: 0, y: 0, width: px, height: px).insetBy(dx: CGFloat(px) * 0.08, dy: CGFloat(px) * 0.08)
                ctx.addEllipse(in: rect)
                ctx.clip()
                ctx.draw(ball, in: rect)
                if let image = ctx.makeImage() { try write(image, "\(dir)/icon_\(base)x\(base)\(scale == 2 ? "@2x" : "").png") }
            }
        }
    }

    static func snapshot(to dir: String) async throws {
        try FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        let orb = try await readyOrb()
        for state in ["vilar", "lyssnar", "tanker", "arbetar", "fragar", "klar", "fel", "sover"] {
            try write(try await orb.render(state, pixels: 520), "\(dir)/\(state).png")
        }
        let model = Model()
        model.hasKey = true
        model.lines = [Line(text: L("Open Notes and write a shopping list", "Öppna Anteckningar och skriv en inköpslista"), mine: true),
                       Line(text: L("Done. I made a new note with **milk, eggs and coffee**.", "Klart. Jag skapade en ny anteckning med **mjölk, ägg och kaffe**."), mine: false)]
        for (name, lines, setup) in [("chat", model.lines, false), ("empty", [], false), ("setup", [], true)] as [(String, [Line], Bool)] {
            model.lines = lines
            model.showSetup = setup
            let size = NSSize(width: 380, height: 500)
            let host = NSHostingView(rootView: ChatView(model: model, opaque: true))
            let window = NSWindow(contentRect: NSRect(origin: .zero, size: size), styleMask: .borderless, backing: .buffered, defer: false)
            window.isOpaque = false
            window.backgroundColor = .clear
            window.contentView = host
            try await Task.sleep(nanoseconds: 500_000_000)
            guard let rep = host.bitmapImageRepForCachingDisplay(in: host.bounds) else { continue }
            host.cacheDisplay(in: host.bounds, to: rep)
            if let image = rep.cgImage { try write(image, "\(dir)/\(name).png") }
        }
    }
}
