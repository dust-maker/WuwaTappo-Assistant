import AppKit
import ApplicationServices
import ServiceManagement

private final class Settings {
    private let lock = NSLock()
    private var value = Options()
    func get() -> Options {
        lock.lock()
        defer { lock.unlock() }
        return value
    }
    func update(_ change: (inout Options) -> Void) {
        lock.lock()
        defer { lock.unlock() }
        change(&value)
    }
}

private func available() -> Bool {
    guard AXIsProcessTrusted(), let session = CGSessionCopyCurrentDictionary() as? [String: Any],
          session["kCGSessionOnConsoleKey"] as? Bool == true,
          session["CGSSessionScreenIsLocked"] as? Bool != true else { return false }
    return true
}

@main
final class Assistant: NSObject, NSApplicationDelegate, NSMenuDelegate {
    static func main() {
        let app = NSApplication.shared
        let delegate = Assistant()
        app.setActivationPolicy(.accessory)
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }

    private let settings = Settings()
    private let worker = DispatchQueue(label: "tappo.assistant.accessibility", qos: .utility)
    private let engine = Engine(PetBridge())
    private let menu = NSMenu()
    private let defaults = UserDefaults.standard
    private var icon: NSStatusItem!
    private var status: NSMenuItem!
    private var last: NSMenuItem!
    private var active: NSMenuItem!
    private var reveal: NSMenuItem!
    private var login: NSMenuItem!
    private var notice: NSMenuItem!
    private var running = false
    private var quitting = false
    private var timer: Timer?

    @discardableResult private func row(_ text: String, _ action: Selector? = nil) -> NSMenuItem {
        let item = NSMenuItem(title: text, action: action, keyEquivalent: "")
        item.target = self
        item.isEnabled = action != nil
        menu.addItem(item)
        return item
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        if let id = Bundle.main.bundleIdentifier,
           NSRunningApplication.runningApplications(withBundleIdentifier: id).count > 1 {
            NSApp.terminate(nil)
            return
        }
        settings.update {
            $0.active = defaults.bool(forKey: "active")
            $0.reveal = defaults.bool(forKey: "reveal")
        }
        icon = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        let image = (NSApp.applicationIconImage.copy() as? NSImage)
        image?.size = NSSize(width: 19, height: 19)
        icon.button?.image = image
        icon.button?.toolTip = "Tappo 宝箱助手"
        menu.autoenablesItems = false
        menu.delegate = self
        row("Tappo 宝箱助手   ·   Mac 预览版")
        status = row("请先在桌宠中登录")
        last = row("本次尚未确认领取")
        notice = row("")
        notice.isHidden = true
        menu.addItem(.separator())
        active = row("开始自动领取", #selector(toggle))
        reveal = row("显示和隐藏时都领取", #selector(toggleReveal))
        row("换号后重新识别并暂停", #selector(reset))
        menu.addItem(.separator())
        login = row("登录 Mac 后启动", #selector(toggleLogin))
        row("检查辅助功能授权…", #selector(access))
        row("使用说明", #selector(help))
        menu.addItem(.separator())
        row("退出助手", #selector(quit))
        icon.menu = menu
        refresh()
        timer = Timer.scheduledTimer(withTimeInterval: 1.6, repeats: true) { [weak self] _ in self?.check() }
        if !defaults.bool(forKey: "welcomed") {
            defaults.set(true, forKey: "welcomed")
            message("菜单栏里的金色宝箱", "请仅运行一个受支持的社区版桌宠。点击金色宝箱，先检查辅助功能授权，再选择「开始自动领取」。默认只检查可见桌宠。\n\n本预览版尚未用真实 Mac 账号验证。助手不读取密码，无法核对 UID。")
        }
        check()
    }

    private func message(_ title: String, _ detail: String, confirm: Bool = false) -> Bool {
        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = detail
        alert.addButton(withTitle: confirm ? "开启" : "知道了")
        if confirm { alert.addButton(withTitle: "取消") }
        return alert.runModal() == .alertFirstButtonReturn
    }

    private func refresh() {
        let opt = settings.get()
        active.title = opt.active ? "暂停自动领取" : "开始自动领取"
        reveal.state = opt.reveal ? .on : .off
        login.state = SMAppService.mainApp.status == .enabled ? .on : .off
        if !opt.active { status.title = "已暂停 · 请确认桌宠账号" }
        else if !AXIsProcessTrusted() { status.title = "请检查辅助功能授权" }
    }
    func menuWillOpen(_ menu: NSMenu) { refresh() }

    private func save() {
        let current = settings.get()
        defaults.set(current.active, forKey: "active")
        defaults.set(current.reveal, forKey: "reveal")
        refresh()
        check()
    }
    private func check() {
        guard !running, !quitting else { return }
        running = true
        let generation = settings.get().generation
        worker.async { [self] in
            let result = autoreleasepool { engine.tick(options: settings.get, available: available) }
            DispatchQueue.main.async { [self] in
                running = false
                if quitting {
                    NSApp.reply(toApplicationShouldTerminate: true)
                    return
                }
                if result.suspendReveal {
                    settings.update { $0.reveal = false }
                    defaults.set(false, forKey: "reveal")
                    notice.title = "自动唤出已停止，请检查桌宠显隐"
                    notice.isHidden = false
                }
                if generation == settings.get().generation {
                    last.title = result.total == 0 ? result.last : "本次 \(result.total) 箱 · \(result.last)"
                    status.title = result.status
                }
                refresh()
            }
        }
    }

    @objc private func toggle() {
        if !settings.get().active && !AXIsProcessTrusted() { access(); return }
        settings.update { $0.active.toggle() }
        save()
    }
    @objc private func toggleReveal() {
        if !settings.get().reveal && !message("允许临时显示桌宠？",
            "仅在能辨认社区桌宠的显示和隐藏菜单时尝试。检查结束后会尝试恢复隐藏。菜单不可读时可能需要手动显示。", confirm: true) { return }
        settings.update { $0.reveal.toggle() }
        notice.isHidden = true
        save()
    }
    @objc private func reset() {
        settings.update { $0.active = false; $0.generation += 1 }
        last.title = "已清空旧记录 · 需要手动开始"
        save()
    }
    @objc private func access() {
        if AXIsProcessTrusted() {
            _ = message("已获得辅助功能授权", "确认只启动一个受支持的社区桌宠，再选择「开始自动领取」。")
        } else {
            let key = kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String
            _ = AXIsProcessTrustedWithOptions([key: true] as CFDictionary)
        }
    }
    @objc private func toggleLogin() {
        do {
            if SMAppService.mainApp.status == .enabled { try SMAppService.mainApp.unregister() }
            else if SMAppService.mainApp.status != .requiresApproval { try SMAppService.mainApp.register() }
            if SMAppService.mainApp.status == .requiresApproval {
                SMAppService.openSystemSettingsLoginItems()
            }
        } catch {
            _ = message("无法修改登录项", "请将应用移至「应用程序」后重试，或在系统设置中管理登录项。")
        }
        refresh()
    }
    @objc private func help() {
        if let file = Bundle.main.url(forResource: "Guide", withExtension: "html") {
            NSWorkspace.shared.open(file)
        }
    }
    @objc private func quit() { NSApp.terminate(nil) }
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        quitting = true
        timer?.invalidate()
        settings.update { $0.active = false }
        return running ? .terminateLater : .terminateNow
    }
}
