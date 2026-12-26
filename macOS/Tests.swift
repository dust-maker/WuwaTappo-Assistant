import Foundation

// The test binary never constructs a PetBridge, requests AX access or sleeps.
private final class FakePet: PetAccess {
    var pid: pid_t = 41
    var present = true
    var hidden = false
    var count: Int? = 3000
    var slots = ["上方"]
    var timers: [Int] = []
    var note = ""
    var allowShow = true
    var allowHide = true
    var changeVisibility = true
    var acceptPress = true
    var chargeImmediately = false
    var reads = 0
    var presses: [String] = []
    var toggles: [Bool] = []

    func read() -> PetFrame? {
        reads += 1
        guard present else { return nil }
        return PetFrame(pid: pid, hidden: hidden, count: hidden ? nil : count,
                        timers: hidden ? [] : timers, slots: hidden ? [] : slots,
                        note: hidden ? "桌宠已隐藏" : note)
    }

    func press(pid: pid_t, slot: String) -> Bool {
        precondition(pid == self.pid && present && !hidden && slots.contains(slot))
        precondition((count ?? -1) >= 1000 && note.isEmpty)
        presses.append(slot)
        if chargeImmediately, let value = count {
            count = value - 1000
            slots.removeAll { $0 == slot }
        }
        return acceptPress
    }

    func setHidden(_ target: Bool, pid: pid_t) -> Bool {
        precondition(pid == self.pid && present && hidden != target)
        toggles.append(target)
        guard (target ? allowHide : allowShow) else { return false }
        if changeVisibility { hidden = target }
        return true
    }
}

private final class Fixture {
    let pet = FakePet()
    var time: TimeInterval = 1000
    var options = Options(active: true, reveal: false, generation: 0)
    var available = true
    var onWait: (() -> Void)?
    lazy var engine = Engine(pet, clock: { [unowned self] in self.time },
                             sleep: { [unowned self] duration in
        self.time += duration
        self.onWait?()
    })

    @discardableResult
    func tick(after seconds: TimeInterval = 0) -> Report {
        time += seconds
        return engine.tick(options: { self.options }, available: { self.available })
    }
}

@main
struct TestSuite {
    static func main() {
        var passed = 0
        func check(_ condition: Bool, _ message: String, line: Int = #line) {
            precondition(condition, "Tests.swift:\(line) — \(message)")
            passed += 1
        }

        do {
            let f = Fixture()
            f.options.active = false
            f.tick()
            f.options.active = true
            f.available = false
            f.tick()
            check(f.pet.reads == 0, "暂停或锁屏时不读取桌宠")
            f.available = true
            f.pet.present = false
            f.tick()
            check(f.pet.presses.isEmpty && f.pet.toggles.isEmpty, "未匹配到客户端时不操作")
        }
        do {
            let f = Fixture()
            f.options.reveal = true
            f.pet.count = 999
            f.tick()
            f.tick(after: 4)
            check(f.pet.presses.isEmpty, "计数不足不尝试领取")
            f.pet.count = 1000
            f.tick()
            f.tick(after: 2.5)
            check(f.pet.presses.isEmpty, "达到门槛后仍要复核")
            let sent = f.tick(after: 0.5)
            check(f.pet.presses == ["上方"], "计数恰好 1000 可领取")
            check(sent.total == 0, "调用成功不代表已领取")
            f.pet.slots = []
            check(f.tick(after: 1).total == 0, "仅按钮消失不能确认扣减")
            f.pet.count = 0
            check(f.tick(after: 1).total == 1, "余额为零也能确认领取")
            check(f.tick(after: 1).total == 1, "相同扣减不能重复确认")
            check(f.pet.toggles.isEmpty, "显示时即使开启唤出也不操作显隐菜单")
        }
        for delta in [899, 900, 997, 1100, 1101] {
            let f = Fixture()
            f.tick()
            f.tick(after: 3)
            f.pet.count = 3000 - delta
            let expected = (900...1100).contains(delta) ? 1 : 0
            check(f.tick(after: 1).total == expected, "扣减差值边界 \(delta)")
        }
        do {
            let f = Fixture()
            f.pet.slots = ["上方", "下方"]
            f.tick()
            f.tick(after: 3)
            check(f.pet.presses == ["上方"], "两槽同时就绪也只能点击一个")
            f.pet.count = 2000
            check(f.tick(after: 1).total == 1, "第一槽确认")
            f.tick(after: 10)
            check(f.pet.presses.count == 1, "开箱间隔内不点击第二槽")
            f.tick(after: 1)
            f.tick(after: 3)
            check(f.pet.presses == ["上方", "下方"], "忽略刚领取的槽并处理另一槽")
            f.pet.count = 1000
            check(f.tick(after: 1).total == 2, "两个槽分别确认")
            f.tick(after: 15)
            f.tick(after: 4)
            check(f.pet.presses.count == 2, "残留的已领取按钮不重复点击")
        }
        do {
            let f = Fixture()
            f.pet.acceptPress = false
            f.tick()
            f.tick(after: 3)
            f.tick(after: 4)
            check(f.pet.presses.count == 1, "调用结果未知也不能连点")
            f.pet.count = 2000
            check(f.tick(after: 1).total == 1, "按钮调用返回失败后仍会核对真实扣减")
        }
        for vanished in [false, true] {
            let f = Fixture()
            f.tick()
            f.tick(after: 3)
            f.pet.count = 2000
            check(f.tick(after: 1).total == 1, "原槽按钮残留时仍能确认")
            f.tick(after: 100)
            f.tick(after: 3)
            check(f.pet.presses.count == 1, "确认后超过 90 秒也不重按残留按钮")
            if vanished {
                f.pet.slots = []
                f.tick(after: 1)
                f.pet.slots = ["上方"]
                f.tick(after: 1)
            } else {
                f.tick(after: 1696)
                check(f.pet.presses.count == 1, "确认后 1799 秒仍避免重复领取")
                f.tick(after: 1)
            }
            f.tick(after: 3)
            check(f.pet.presses.count == 2, vanished ? "按钮消失后可处理新槽" : "冷却一整轮后重新复核")
        }
        do {
            let f = Fixture()
            f.tick()
            f.tick(after: 3)
            check(f.tick(after: 26).total == 0, "反馈超时不计成功")
            f.pet.count = 2000
            check(f.tick(after: 6).total == 0, "超时后的变化不计入旧点击")
            f.tick(after: 83)
            check(f.pet.presses.count == 1, "超时后等待 90 秒")
            f.tick(after: 1)
            f.tick(after: 3)
            check(f.pet.presses.count == 2, "等待结束且复核后允许重试")
        }
        do {
            let f = Fixture()
            f.tick()
            f.options.active = false
            f.tick(after: 3)
            f.options.active = true
            f.tick()
            check(f.pet.presses.isEmpty, "继续时重新复核")
            f.tick(after: 3)
            check(f.pet.presses.count == 1, "换号前有待确认的点击")
            f.options.active = false
            f.options.generation += 1
            f.pet.count = 2000
            let reads = f.pet.reads
            check(f.tick(after: 2).total == 0 && f.pet.reads == reads, "换号后保持暂停")
            f.options.active = true
            check(f.tick().total == 0, "新账号不继承待确认的旧点击")
            f.tick(after: 3)
            check(f.pet.presses.count == 2, "新账号不继承旧槽的重试限制")
            f.pet.pid += 1
            f.pet.count = 1000
            check(f.tick(after: 1).total == 0, "进程重启后也清除旧的待确认状态")
        }
        do {
            let f = Fixture()
            f.pet.hidden = true
            f.tick()
            check(f.pet.toggles.isEmpty, "默认不主动显示隐藏的桌宠")
            f.options.reveal = true
            f.pet.slots = ["上方", "下方"]
            f.pet.chargeImmediately = true
            let first = f.tick()
            check(first.total == 1 && !first.suspendReveal, "唤出后确认第一槽")
            check(f.pet.hidden && f.pet.toggles == [false, true], "操作后恢复原隐藏状态")
            f.tick(after: 10)
            check(f.pet.toggles.count == 2, "不会立即再次唤出")
            check(f.tick(after: 10).total == 2, "第二次唤出确认另一槽")
            check(f.pet.presses == ["上方", "下方"] && f.pet.hidden, "两次唤出各领一槽并隐藏")
        }
        do {
            let f = Fixture()
            f.options.reveal = true
            f.pet.slots = []
            f.pet.timers = [300, 45]
            f.tick()
            f.pet.hidden = true
            f.tick(after: 48)
            check(f.pet.toggles.isEmpty, "按最短倒计时加缓冲等待")
            f.tick(after: 1)
            check(f.pet.toggles == [false, true] && f.pet.presses.isEmpty, "到时仍须检查实际按钮")
        }
        do {
            let f = Fixture()
            f.pet.hidden = true
            f.options.reveal = true
            f.pet.count = 999
            f.tick()
            check(f.pet.presses.isEmpty && f.pet.hidden, "隐藏时计数不足仍恢复隐藏")
            f.tick(after: 120)
            check(f.pet.toggles.count == 2, "计数不足时降低唤出频率")
        }
        do {
            let f = Fixture()
            f.options.reveal = true
            f.pet.hidden = true
            f.onWait = { [unowned f] in
                if f.time >= 1001 { f.options.active = false }
            }
            f.tick()
            check(f.pet.presses.isEmpty && f.pet.hidden, "唤出途中暂停，取消点击并恢复隐藏")
        }
        do {
            let f = Fixture()
            f.options.reveal = true
            f.pet.hidden = true
            f.onWait = { [unowned f] in f.options.active = false }
            let result = f.tick()
            check(f.pet.toggles == [false, true] && f.pet.hidden, "唤出后首次读取前暂停也恢复隐藏")
            check(!result.suspendReveal && f.pet.presses.isEmpty, "主动取消且恢复成功不误判为菜单故障")
        }
        do {
            let f = Fixture()
            f.options.reveal = true
            f.pet.hidden = true
            f.pet.allowShow = false
            check(f.tick().suspendReveal, "无法显示时请求停用唤出")
            check(f.pet.toggles == [false] && f.pet.presses.isEmpty, "显示失败后不盲目切换")
        }
        do {
            let f = Fixture()
            f.options.reveal = true
            f.pet.hidden = true
            f.pet.changeVisibility = false
            check(f.tick().suspendReveal && f.pet.presses.isEmpty, "菜单无响应时限制等待并停用唤出")
            check(f.time <= 1012 && f.pet.toggles == [false], "等待有上限且不重复切换")
        }
        do {
            let f = Fixture()
            f.options.reveal = true
            f.pet.hidden = true
            f.pet.allowHide = false
            f.pet.slots = []
            check(f.tick().suspendReveal && !f.pet.hidden, "恢复失败不能报告为已隐藏")
            check(f.pet.toggles == [false, true], "恢复失败后不反复操作菜单")
        }
        do {
            let f = Fixture()
            f.options.reveal = true
            f.pet.hidden = true
            f.onWait = { [unowned f] in f.pet.pid += 1 }
            check(f.tick().suspendReveal, "唤出期间进程改变时停止切换")
            check(f.pet.toggles == [false] && f.pet.presses.isEmpty, "不能操作另一个桌宠进程")
        }
        let invalid: [(Int?, [String], [Int], String)] = [
            (nil, ["上方"], [], ""), (-1, ["上方"], [], ""),
            (3000, ["上方", "上方"], [], ""), (3000, ["侧面"], [], ""),
            (3000, ["下方"], [-1], ""), (3000, ["上方"], [1801], ""),
            (3000, ["上方"], [1, 2], ""), (3000, ["上方"], [], "界面不明确")
        ]
        for (i, frame) in invalid.enumerated() {
            let f = Fixture()
            f.pet.count = frame.0
            f.pet.slots = frame.1
            f.pet.timers = frame.2
            f.pet.note = frame.3
            f.tick()
            f.tick(after: 4)
            check(f.pet.presses.isEmpty, "不可信的界面信息 \(i) 不触发点击")
        }
        print("macOS offline checks passed: \(passed)")
    }
}
