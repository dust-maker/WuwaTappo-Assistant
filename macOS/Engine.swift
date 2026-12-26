import Foundation

protocol PetAccess {
    func read() -> PetFrame?
    func press(pid: pid_t, slot: String) -> Bool
    func setHidden(_ hidden: Bool, pid: pid_t) -> Bool
}
extension PetBridge: PetAccess {}

struct Options: Equatable {
    var active = false
    var reveal = false
    var generation = 0
}

struct Report {
    var status = "等待开始"
    var last = "本次尚未确认领取"
    var total = 0
    var suspendReveal = false
}

// One worker owns all AX interactions. A user pause or account change cancels
// an in-flight check, but we still try to put back a pet that we revealed.
final class Engine {
    private let bridge: PetAccess
    private let now: () -> TimeInterval
    private let wait: (TimeInterval) -> Void
    private var report = Report()
    private var generation = -1
    private var client: pid_t?
    private var pending: (slot: String, count: Int, at: TimeInterval)?
    private var firstSeen: [String: TimeInterval] = [:]
    private var tried: [String: TimeInterval] = [:]
    private var confirmed: [String: TimeInterval] = [:]
    private var retryAfter: TimeInterval = 0
    private var nextWake: TimeInterval = 0

    init(_ bridge: PetAccess, clock: @escaping () -> TimeInterval = { Date().timeIntervalSince1970 },
         sleep: @escaping (TimeInterval) -> Void = { Thread.sleep(forTimeInterval: $0) }) {
        self.bridge = bridge
        now = clock
        wait = sleep
    }

    private func reset() {
        client = nil
        pending = nil
        firstSeen.removeAll()
        tried.removeAll()
        confirmed.removeAll()
        retryAfter = 0
        nextWake = 0
        report = Report()
    }

    func tick(options: () -> Options, available: () -> Bool) -> Report {
        let config = options()
        if config.generation != generation {
            reset()
            generation = config.generation
        }
        report.suspendReveal = false
        func valid() -> Bool { config.active && config == options() && available() }
        func idle(_ status: String) -> Report {
            firstSeen.removeAll()
            report.status = status
            return report
        }
        guard config.active else { return idle("自动领取已暂停") }
        guard available() else { return idle("等待解锁或辅助功能授权") }
        guard let frame = bridge.read() else { return idle("请只运行一个受支持的桌宠") }
        if client != frame.pid { reset(); client = frame.pid }
        guard valid() else { return idle("当前检查已中止") }
        if !frame.hidden {
            inspect(frame, valid)
            return report
        }
        firstSeen.removeAll()
        guard config.reveal else { return idle("桌宠已隐藏，等待显示") }
        guard now() >= max(nextWake, retryAfter) else { return idle("已隐藏，等待下次检查") }
        guard valid(), bridge.setHidden(false, pid: frame.pid) else {
            report.suspendReveal = true
            return idle("无法识别显示菜单，已停用唤出")
        }

        var shown = false
        let before = report.total
        let start = now()
        nextWake = start + 120
        for _ in 0..<30 {
            wait(0.35)
            guard valid(), now() - start < 12 else { break }
            guard let current = bridge.read(), current.pid == frame.pid else { break }
            if current.hidden {
                if shown { break }
                continue
            }
            shown = true
            inspect(current, valid)
            if report.total > before || (pending == nil && current.slots.isEmpty && current.count != nil) { break }
            if pending == nil && (current.count ?? 1000) < 1000 { break }
        }
        firstSeen.removeAll()
        var restored = false
        if available(), let current = bridge.read(), current.pid == frame.pid {
            if current.hidden {
                restored = true
            } else if bridge.setHidden(true, pid: frame.pid) {
                for _ in 0..<8 {
                    wait(0.25)
                    guard available(), let check = bridge.read(), check.pid == frame.pid else { break }
                    if check.hidden { restored = true; break }
                }
            }
        }
        if !restored || (!shown && config == options()) {
            report.suspendReveal = true
            report.status = "未确认显隐状态，请手动检查桌宠"
        } else {
            if pending != nil { nextWake = now() + 12 }
            report.status = "已恢复隐藏"
        }
        return report
    }

    private func inspect(_ f: PetFrame, _ valid: () -> Bool) {
        let time = now()
        let ready = Set(f.slots)
        guard f.note.isEmpty, let count = f.count, count >= 0, ready.count == f.slots.count,
              ready.isSubset(of: ["上方", "下方"]), f.slots.count + f.timers.count <= 2,
              f.timers.allSatisfy({ (0...1800).contains($0) }) else {
            report.status = f.note.isEmpty ? "无法确认计数或宝箱位置" : f.note
            firstSeen.removeAll()
            return
        }
        confirmed = confirmed.filter { ready.contains($0.key) && time - $0.value < 1800 }
        // Never infer a successful claim from a disappearing button alone.
        if let p = pending {
            let elapsed = time - p.at
            if (0...30).contains(elapsed), (900...1100).contains(p.count - count) {
                report.total += 1
                if ready.contains(p.slot) { confirmed[p.slot] = time }
                report.last = "\(p.slot)宝箱计数下降 \(p.count - count)"
                report.status = "已观察到计数变化"
                pending = nil
                nextWake = time + (ready.subtracting([p.slot]).isEmpty ? 120 : 18)
            } else if elapsed < 0 || elapsed >= 25 {
                report.last = "\(p.slot)宝箱未确认，请检查背包"
                report.status = "暂停重试"
                pending = nil
                retryAfter = time + 90
            } else {
                report.status = "正在核对桌宠计数"
            }
            return
        }
        firstSeen = firstSeen.filter { ready.contains($0.key) }
        if f.timers.count == 2, let seconds = f.timers.min() {
            nextWake = time + Double(seconds) + 4
        } else if !ready.isEmpty {
            nextWake = time + (count < 1000 ? 180 : 18)
        }
        guard count >= 1000, !ready.isEmpty, time >= retryAfter else {
            firstSeen.removeAll()
            report.status = count < 1000 ? "计数不足 1000" : ready.isEmpty ? "已匹配，等待宝箱" : "等待上次开箱结束"
            return
        }
        report.status = "正在复核宝箱"
        for slot in f.slots {
            if confirmed[slot] != nil { continue }
            if let last = tried[slot], time - last < 90 { continue }
            guard let start = firstSeen[slot], time >= start, time - start < 12 else {
                firstSeen[slot] = time
                continue
            }
            guard time - start >= 3 else { continue }
            guard valid() else { firstSeen.removeAll(); return }
            firstSeen.removeAll()
            tried[slot] = time
            retryAfter = time + 12
            pending = (slot, count, time)
            let accepted = bridge.press(pid: f.pid, slot: slot)
            report.status = accepted ? "已调用\(slot)宝箱，等待计数" : "操作结果未明，等待复核"
            return
        }
    }
}
