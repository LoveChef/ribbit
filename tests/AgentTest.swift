// Runs the Mac agent loop against tests/mock.py with a fake computer.
import Foundation

final class Fake: Computer {
    var ran: [String] = []
    var released = 0
    func releaseAll() { released += 1 }
    func run(_ name: String, _ input: [String: Any]) async throws -> [[String: Any]] {
        ran.append(name)
        if name == "key" { throw ControlError.message("boom") }
        return [textBlock("OK")]
    }
}

@main
struct AgentTest {
    static func main() async throws {
        var failed = false
        for allow in [true, false] {
            let fake = Fake()
            var asked = 0
            var said: [String] = []
            let events = AgentEvents(say: { said.append($0) }, status: { _ in }, approve: { _ in asked += 1; return allow }, beforeAction: {})
            let agent = Agent(computer: fake, endpoint: URL(string: "http://127.0.0.1:8765/\(allow)")!)
            try await agent.send("test", key: "dummy", model: "claude-opus-5-6", effort: "low", events: events)
            let expected = allow ? ["screenshot", "left_click", "key"] : ["screenshot"]
            let ok = fake.ran == expected && asked == 1 && said.last == "done" && fake.released == 1
            print(ok ? "PASS" : "FAIL", "allow=\(allow) ran=\(fake.ran) asked=\(asked) said=\(said)")
            failed = failed || !ok
        }
        for combo in ["cmd+minus", "cmd+plus", "cmd+equal", "ctrl+period", "Page_Down", "pageup", "KP_Enter", "Super_L+space", "cmd+slash"] {
            do { _ = try MacComputer().parseCombo(combo) } catch { print("FAIL key \(combo)"); failed = true }
        }
        exit(failed ? 1 : 0)
    }
}
