import AppKit
import ApplicationServices

struct PetFrame {
    let pid: pid_t
    let hidden: Bool
    let count: Int?
    let timers: [Int]
    let slots: [String]
    let note: String
}

// The caller serializes reads and actions. All coordinates below are AX points
// used to validate the layout. Only an AXPress on an identified element can act.
final class PetBridge {
    private let clients = [
        "dev.w33d.wuwatappo.cn.mac": "Wuwa Tappo CN Mac",
        "dev.w33d.wuwatappo.global.mac": "Wuwa Tappo Global Mac"
    ]

    private struct Button {
        let element: AXUIElement
        let bounds: CGRect
        let classes: Set<String>
    }

    private struct Toggle {
        let element: AXUIElement
        let title: String
        let hides: Bool
    }

    private var previous: (pid: pid_t, buttons: [String: Button])?

    private func client() -> NSRunningApplication? {
        guard AXIsProcessTrusted() else { return nil }
        let apps = clients.keys.flatMap {
            NSRunningApplication.runningApplications(withBundleIdentifier: $0)
        }.filter { !$0.isTerminated }
        guard apps.count == 1, apps[0].isFinishedLaunching, !apps[0].isHidden else { return nil }
        return apps[0]
    }

    private func appElement(_ pid: pid_t) -> AXUIElement {
        let app = AXUIElementCreateApplication(pid)
        AXUIElementSetMessagingTimeout(app, 0.6)
        return app
    }

    // The community client changes the *available action* to "Show" when
    // hidden. Some macOS versions expose the menu only while it is open.
    // Never press the status icon or infer a hidden pet from absent controls.
    private func toggle(in app: AXUIElement) -> Toggle? {
        guard let raw = app.attr("AXExtrasMenuBar"),
              CFGetTypeID(raw) == AXUIElementGetTypeID(),
              let nodes = descendants(raw as! AXUIElement, limit: 160) else { return nil }
        var matches: [Toggle] = []
        for node in nodes where node.role == "AXMenuItem" {
            guard let title = node.attr("AXTitle") as? String else { continue }
            let hides: Bool
            switch title.lowercased() {
            case "显示桌宠", "顯示桌寵", "show pet", "show desktop pet": hides = false
            case "隐藏桌宠", "隱藏桌寵", "hide pet", "hide desktop pet": hides = true
            default: continue
            }
            matches.append(Toggle(element: node, title: title, hides: hides))
        }
        return matches.count == 1 ? matches[0] : nil
    }

    func setHidden(_ hidden: Bool, pid: pid_t) -> Bool {
        previous = nil
        guard client()?.processIdentifier == pid,
              let item = toggle(in: appElement(pid)), item.hides == hidden,
              item.element.pressable, client()?.processIdentifier == pid,
              item.element.attr("AXTitle") as? String == item.title else { return false }
        return item.element.press()
    }

    // Reject truncated trees rather than treating a partial match as unique.
    private func descendants(_ root: AXUIElement, limit: Int) -> [AXUIElement]? {
        var nodes = [root]
        var index = 0
        let deadline = ProcessInfo.processInfo.systemUptime + 1.5
        while index < nodes.count {
            guard ProcessInfo.processInfo.systemUptime < deadline else { return nil }
            var raw: CFTypeRef?
            let result = AXUIElementCopyAttributeValue(nodes[index], "AXChildren" as CFString, &raw)
            index += 1
            if result == .attributeUnsupported || result == .noValue { continue }
            guard result == .success, let children = raw as? [AXUIElement],
                  nodes.count + children.count <= limit else { return nil }
            nodes.append(contentsOf: children)
        }
        return nodes
    }

    private func slot(_ rect: CGRect, in dock: CGRect) -> String? {
        let x = (rect.midX - dock.minX) / dock.width
        let y = (rect.midY - dock.minY) / dock.height
        guard abs(x - 0.5) > 0.21, abs(x - 0.5) < 1.15,
              y > 0.15, y < 0.95, rect.width < dock.width, rect.height < dock.height else { return nil }
        return y < 0.62 ? "上方" : "下方"
    }

    private func ready(_ node: AXUIElement, _ css: Set<String>) -> Bool {
        guard css.contains("reward-btn") || css.contains("chest-btn"),
              ["AXButton", "AXGroup", "AXImage", "AXLink"].contains(node.role),
              node.pressable else { return false }
        let fields = css.sorted() + ["AXTitle", "AXDescription", "AXHelp", "AXValue"].compactMap {
            node.attr($0) as? String
        }
        let blocked = #"[0-9]\s*[:：]\s*[0-9]|倒计时|冷却|未就绪|不足|剩余|cooldown|disabled|empty|timer|countdown|locked|opening|pending|loading|unavailable|--open|--press"#
        return fields.joined(separator: " ").lowercased().range(of: blocked, options: .regularExpression) == nil
    }

    private func counter(_ node: AXUIElement) -> Int? {
        guard node.role == "AXStaticText", let label = node.attr("AXValue") as? String else { return nil }
        let value = label.trimmingCharacters(in: .whitespacesAndNewlines)
        guard value.range(of: #"^(?:[0-9]{1,9}|[0-9]{1,3}(?:,[0-9]{3}){1,2})\+?$"#,
                          options: .regularExpression) != nil else { return nil }
        return Int(value.filter { $0 != "," && $0 != "+" })
    }

    private func seconds(_ node: AXUIElement) -> Int? {
        for key in ["AXDescription", "AXTitle", "AXValue"] {
            guard let raw = node.attr(key) as? String else { continue }
            let value = raw.trimmingCharacters(in: .whitespacesAndNewlines)
            guard value.range(of: #"^[0-9]{1,2}:[0-5][0-9]$"#, options: .regularExpression) != nil else { continue }
            let parts = value.split(separator: ":").compactMap { Int($0) }
            if parts.count == 2 {
                let result = 60 * parts[0] + parts[1]
                if result <= 1800 { return result }
            }
        }
        return nil
    }

    func read() -> PetFrame? {
        previous = nil
        guard let running = client(), let id = running.bundleIdentifier,
              let name = clients[id] else { return nil }
        let pid = running.processIdentifier
        let app = appElement(pid)
        func waiting(_ note: String, hidden: Bool = false) -> PetFrame {
            PetFrame(pid: pid, hidden: hidden, count: nil, timers: [], slots: [], note: note)
        }
        let menu = toggle(in: app)
        guard let windows = app.attr("AXWindows") as? [AXUIElement], windows.count <= 8 else {
            return waiting("无法读取桌宠窗口")
        }
        var pages: [([AXUIElement], CGRect)] = []
        for win in windows where win.attr("AXTitle") as? String == name {
            if win.attr("AXMinimized") as? Bool == true { continue }
            guard let nodes = descendants(win, limit: 500) else { return waiting("桌宠界面繁忙，请关闭其他面板") }
            let docks = nodes.filter { $0.css.contains("pet-dock-content") }
            if docks.isEmpty { continue }
            guard docks.count == 1, nodes.filter({ $0.role == "AXWebArea" }).count == 1,
                  let dock = docks[0].bounds, dock.width >= 25, dock.height >= 25,
                  win.bounds?.intersects(dock) == true else { return waiting("无法核对桌宠布局") }
            pages.append((nodes, dock))
        }
        if menu?.hides == false {
            return pages.isEmpty ? waiting("桌宠已隐藏", hidden: true) : waiting("桌宠正在切换显示状态")
        }
        guard pages.count == 1 else { return waiting("请显示一个桌宠，检查是否能读取控件") }
        let (nodes, dock) = pages[0]
        var numbers: [Int] = []
        var buttons: [String: Button] = [:]
        var timers: [String: Int] = [:]
        for node in nodes {
            let css = node.css
            if css.contains("reward-countdown") || css.contains("reward-btn") || css.contains("chest-btn") {
                guard let rect = node.bounds, let side = slot(rect, in: dock),
                      timers[side] == nil, buttons[side] == nil else { return waiting("宝箱位置不明确") }
                if css.contains("reward-countdown") {
                    guard let time = seconds(node) else { return waiting("无法辨认宝箱倒计时") }
                    timers[side] = time
                } else if ready(node, css) {
                    buttons[side] = Button(element: node, bounds: rect, classes: css)
                } else {
                    return waiting("宝箱正在变化或未开放辅助功能操作")
                }
            } else if node.role == "AXStaticText", let rect = node.bounds, dock.contains(CGPoint(x: rect.midX, y: rect.midY)),
                      rect.midY > dock.minY + 0.68 * dock.height, let number = counter(node) {
                numbers.append(number)
            }
        }
        guard numbers.count == 1 else { return waiting("无法唯一识别桌宠计数") }
        guard client()?.processIdentifier == pid else { return nil }
        previous = (pid, buttons)
        return PetFrame(pid: pid, hidden: false, count: numbers[0], timers: timers.values.sorted(),
                        slots: ["上方", "下方"].filter { buttons[$0] != nil }, note: "")
    }

    func press(pid: pid_t, slot: String) -> Bool {
        defer { previous = nil }
        guard previous?.pid == pid, let old = previous?.buttons[slot],
              let current = read(), current.pid == pid, !current.hidden, (current.count ?? 0) >= 1000,
              let new = previous?.buttons[slot], CFEqual(old.element, new.element), old.classes == new.classes,
              old.bounds.close(to: new.bounds), new.element.css == new.classes,
              ready(new.element, new.classes), new.element.bounds?.close(to: new.bounds) == true,
              client()?.processIdentifier == pid else { return false }
        return new.element.press()
    }
}

private extension CGRect {
    func close(to other: CGRect) -> Bool {
        abs(midX - other.midX) <= 8 && abs(midY - other.midY) <= 8 &&
        abs(width - other.width) <= 8 && abs(height - other.height) <= 8
    }
}

private extension AXUIElement {
    func attr(_ key: String) -> CFTypeRef? {
        var raw: CFTypeRef?
        return AXUIElementCopyAttributeValue(self, key as CFString, &raw) == .success ? raw : nil
    }

    var role: String { attr("AXRole") as? String ?? "" }
    var css: Set<String> { Set(attr("AXDOMClassList") as? [String] ?? []) }

    var bounds: CGRect? {
        var point = CGPoint.zero
        var size = CGSize.zero
        guard let p = attr("AXPosition"), let s = attr("AXSize"),
              CFGetTypeID(p) == AXValueGetTypeID(), CFGetTypeID(s) == AXValueGetTypeID(),
              AXValueGetValue(p as! AXValue, .cgPoint, &point), AXValueGetValue(s as! AXValue, .cgSize, &size),
              point.x.isFinite, point.y.isFinite, size.width.isFinite, size.height.isFinite,
              size.width > 1, size.height > 1 else { return nil }
        return CGRect(origin: point, size: size)
    }

    var pressable: Bool {
        var names: CFArray?
        return attr("AXEnabled") as? Bool == true &&
            AXUIElementCopyActionNames(self, &names) == .success &&
            (names as? [String])?.contains(kAXPressAction) == true
    }

    func press() -> Bool {
        AXUIElementPerformAction(self, kAXPressAction as CFString) == .success
    }
}
