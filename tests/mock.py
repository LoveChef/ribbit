"""Stand-in for the Messages API: one batch of tool calls, then a reply."""
import json, sys
from http.server import BaseHTTPRequestHandler, HTTPServer

CALLS = [("screenshot", {}), ("left_click", {"coordinate": [10, 10]}), ("key", {"text": "Return"}), ("type", {"text": "x"})]

class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        body = json.loads(self.rfile.read(int(self.headers["content-length"])))
        last = body["messages"][-1]["content"]
        results = [b for b in last if b.get("type") == "tool_result"]
        if not results:
            content = [{"type": "tool_use", "id": f"t{i}", "name": n, "input": a, "toolset_name": "computer"}
                       for i, (n, a) in enumerate(CALLS, 1)]
            reply = {"stop_reason": "tool_use", "content": content}
        else:
            ok = ([r["tool_use_id"] for r in results] == ["t1", "t2", "t3", "t4"]
                  and all(r.get("toolset_name") == "computer" for r in results))
            text = "done" if ok else "BAD TOOL RESULTS"
            if not ok:
                sys.stderr.write(text + "\n")
            reply = {"stop_reason": "end_turn", "content": [{"type": "text", "text": text}]}
        data = json.dumps(reply).encode()
        self.send_response(200 if reply["content"][0].get("text") != "BAD TOOL RESULTS" else 400)
        self.send_header("content-type", "application/json")
        self.send_header("content-length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def log_message(self, *args):
        pass

HTTPServer(("127.0.0.1", 8765), Handler).serve_forever()
