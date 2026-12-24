// The floating orb: our frog Ribbit, drawn by Resources/orb.html in a transparent web view.
import AppKit
import WebKit

@MainActor
final class OrbView: NSView, WKNavigationDelegate {
    private let web: WKWebView
    private var loaded = false
    private var mood = "vilar"
    var onReady: (() -> Void)?
    var onClick: (() -> Void)?
    private var start = NSPoint.zero
    private var origin = NSPoint.zero
    private var dragged = false

    init(side: CGFloat) {
        let frame = NSRect(x: 0, y: 0, width: side, height: side)
        web = WKWebView(frame: frame)
        super.init(frame: frame)
        web.setValue(false, forKey: "drawsBackground")
        web.autoresizingMask = [.width, .height]
        web.navigationDelegate = self
        addSubview(web)
        if let url = Bundle.main.url(forResource: "orb", withExtension: "html"),
           let html = try? String(contentsOf: url, encoding: .utf8) {
            web.loadHTMLString(html, baseURL: nil)
        }
    }
    required init?(coder: NSCoder) { nil }

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        loaded = true
        js("setState('\(mood)')")
        onReady?()
    }

    private func js(_ code: String) { if loaded { web.evaluateJavaScript(code, completionHandler: nil) } }
    func setMood(_ m: String) { mood = m; js("setState('\(m)')") }
    func look(_ dx: CGFloat, _ dy: CGFloat) { js("setLook(\(Int(dx)),\(Int(dy)))") }
    func poke() { js("poke()") }

    /// Renders one settled frame of a state as a square bitmap.
    func render(_ state: String, pixels: Int) async throws -> CGImage {
        let result = try await web.evaluateJavaScript("snapshot('\(state)',\(pixels))")
        guard let url = result as? String, let comma = url.firstIndex(of: ","),
              let data = Data(base64Encoded: String(url[url.index(after: comma)...])),
              let image = NSBitmapImageRep(data: data)?.cgImage else {
            throw ControlError.message("Could not render the orb.")
        }
        return image
    }

    // Click opens the chat, drag moves the orb. The web view never gets the events.
    override func hitTest(_ point: NSPoint) -> NSView? { frame.contains(point) ? self : nil }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with event: NSEvent) {
        start = NSEvent.mouseLocation
        origin = window?.frame.origin ?? .zero
        dragged = false
    }
    override func mouseDragged(with event: NSEvent) {
        let now = NSEvent.mouseLocation
        if hypot(now.x - start.x, now.y - start.y) > 3 { dragged = true }
        if dragged { window?.setFrameOrigin(NSPoint(x: origin.x + now.x - start.x, y: origin.y + now.y - start.y)) }
    }
    override func mouseUp(with event: NSEvent) { if !dragged { poke(); onClick?() } }
}
