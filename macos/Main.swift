import AppKit
import Darwin

private let files = FileManager.default
private let edition = "java-1.21.4"
private let support = files.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
private let documents = files.urls(for: .documentDirectory, in: .userDomainMask)[0]
private let saves = support.appendingPathComponent("minecraft/saves")
private let educationPaths = [
    "Minecraftpe/Games/com.mojang/minecraftWorlds",
    "Minecraft Education Edition/games/com.mojang/minecraftWorlds"
].map { support.appendingPathComponent($0) }

func isDirectory(_ url: URL) -> Bool {
    var directory: ObjCBool = false
    return files.fileExists(atPath: url.path, isDirectory: &directory) && directory.boolValue
}

struct ConversionError: LocalizedError {
    let errorDescription: String?
    init(_ message: String) { errorDescription = message }
}

struct World {
    let input: URL
    let output: URL
    let archive: Bool
}

func isWorld(_ url: URL, storage: String) -> Bool {
    files.fileExists(atPath: url.appendingPathComponent("level.dat").path)
        && isDirectory(url.appendingPathComponent(storage))
}

struct Stopped: Error {}

func checkJob(_ job: Progress, at folder: URL? = nil) throws {
    if job.isCancelled { throw Stopped() }
    if let location = folder {
        let values = try URL(fileURLWithPath: location.path).resourceValues(forKeys: [.volumeAvailableCapacityKey])
        guard let space = values.volumeAvailableCapacity, space >= 256 * 1024 * 1024 else {
            throw ConversionError("空き容量を確認してください（256 MiB以上必要）。 " + location.path)
        }
    }
}

func discover(_ source: URL, classroom: Bool, destination: URL?, job: Progress,
              failures: inout Int, report: (String) -> Void) throws -> [World] {
    var results = [World]()
    func entries(_ folder: URL) throws -> [URL] {
        try checkJob(job)
        do {
            return try files.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.isSymbolicLinkKey],
                                                 options: .skipsHiddenFiles).sorted { $0.path < $1.path }
        } catch {
            failures += 1
            report("読み取り失敗 \(folder.path) — \(error.localizedDescription)")
            return []
        }
    }
    func visit(_ input: URL, student: URL?, depth: Int) throws {
        try checkJob(job)
        let properties = try input.resourceValues(forKeys: [.isSymbolicLinkKey, .isDirectoryKey, .isRegularFileKey])
        guard properties.isSymbolicLink != true else { return }
        let parent = destination ?? (student ?? documents).appendingPathComponent(edition)
        if properties.isRegularFile == true && ["mcworld", "mkworld"].contains(input.pathExtension.lowercased()) {
            var name = input.deletingPathExtension().lastPathComponent
            if let student = student, destination != nil { name = student.lastPathComponent + " - " + name }
            results.append(World(input: input, output: parent.appendingPathComponent(name), archive: true))
            return
        }
        guard properties.isDirectory == true, input.lastPathComponent != "MC-Migrate-Backups",
              input.standardizedFileURL.path != parent.standardizedFileURL.path,
              !isWorld(input, storage: "region") else { return }
        if !isWorld(input, storage: "db") {
            guard depth > 0 else { return }
            for item in try entries(input) {
                do { try visit(item, student: student, depth: depth - 1) }
                catch is Stopped { throw Stopped() }
                catch {
                    failures += 1
                    report("読み取り失敗 \(item.path) — \(error.localizedDescription)")
                }
            }
            return
        }
        guard !classroom else { return }
        let titleFile = input.appendingPathComponent("levelname.txt")
        var title = ""
        if files.fileExists(atPath: titleFile.path) {
            title = try String(contentsOf: titleFile, encoding: .utf8).components(separatedBy: .newlines).first ?? ""
        }
        let clean = title.replacingOccurrences(of: "[/:\\\\\\p{Cc}]", with: "_",
                                               options: .regularExpression).trimmingCharacters(in: .whitespaces)
        let name = clean.isEmpty ? input.lastPathComponent : "\(clean.prefix(40)) [\(input.lastPathComponent)]"
        results.append(World(input: input, output: parent.appendingPathComponent(name), archive: false))
    }
    if classroom {
        for student in try entries(source) where isDirectory(student) {
            do { try visit(student, student: student, depth: 9) }
            catch is Stopped { throw Stopped() }
            catch {
                failures += 1
                report("読み取り失敗 \(student.path) — \(error.localizedDescription)")
            }
        }
    } else {
        let parent = destination ?? documents.appendingPathComponent(edition)
        let prefix = source.resolvingSymlinksInPath().standardizedFileURL.path.lowercased()
        let target = parent.resolvingSymlinksInPath().standardizedFileURL.path.lowercased()
        guard target != prefix && !target.hasPrefix(prefix + "/") else {
            throw ConversionError("教育版の保存フォルダの外に保存先を指定してください。")
        }
        try visit(source, student: nil, depth: 9)
    }
    return results
}

func copyWorld(_ input: URL, to output: URL, job: Progress) throws {
    try files.createDirectory(at: output, withIntermediateDirectories: false)
    for item in try files.contentsOfDirectory(at: input, includingPropertiesForKeys: nil) {
        try checkJob(job, at: output)
        let info = try item.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey, .isRegularFileKey])
        guard info.isSymbolicLink != true else { throw ConversionError("リンクを含むワールドです。 " + item.path) }
        let target = output.appendingPathComponent(item.lastPathComponent)
        if info.isDirectory == true {
            try copyWorld(item, to: target, job: job)
        } else {
            guard info.isRegularFile == true else { throw ConversionError("通常ファイルではありません。 " + item.path) }
            guard files.createFile(atPath: target.path, contents: nil) else {
                throw ConversionError("書き込めません。 " + target.path)
            }
            let reader = try FileHandle(forReadingFrom: item)
            defer { reader.closeFile() }
            let writer = try FileHandle(forWritingTo: target)
            defer { writer.closeFile() }
            while let data = try reader.read(upToCount: 1024 * 1024), !data.isEmpty {
                try checkJob(job, at: output)
                try writer.write(contentsOf: data)
            }
        }
    }
}

func run(_ program: URL, _ arguments: [String], log: URL, job: Progress) throws {
    try checkJob(job, at: log.deletingLastPathComponent())
    _ = files.createFile(atPath: log.path, contents: nil)
    let handle = try FileHandle(forWritingTo: log)
    defer { handle.closeFile() }
    let process = Process()
    process.executableURL = program
    process.arguments = arguments
    process.standardInput = FileHandle.nullDevice
    process.standardOutput = handle
    process.standardError = handle
    try process.run()
    let deadline = ProcessInfo.processInfo.systemUptime + 1800
    do {
        while process.isRunning {
            try checkJob(job, at: log.deletingLastPathComponent())
            if ProcessInfo.processInfo.systemUptime >= deadline {
                throw ConversionError("処理時間の上限（30分）を超えました。")
            }
            Thread.sleep(forTimeInterval: 0.2)
        }
    } catch {
        if process.isRunning { process.terminate() }
        for _ in 0..<20 {
            if !process.isRunning { break }
            Thread.sleep(forTimeInterval: 0.1)
        }
        if process.isRunning {
            Darwin.kill(process.processIdentifier, SIGKILL)
            for _ in 0..<20 {
                if !process.isRunning { break }
                Thread.sleep(forTimeInterval: 0.1)
            }
        }
        throw error
    }
    try checkJob(job)
    guard process.terminationStatus == 0 else {
        let reader = try FileHandle(forReadingFrom: log)
        defer { reader.closeFile() }
        let size = try reader.seekToEnd()
        try reader.seek(toOffset: size > 2500 ? size - 2500 : 0)
        let data = try reader.read(upToCount: 2500) ?? Data()
        let details = String(decoding: data.suffix(2500), as: UTF8.self)
        throw ConversionError("終了コード \(process.terminationStatus)\n\(details)")
    }
}

enum Duplicate { case skip, number, backup, cancel }

final class DuplicatePolicy {
    var remembered: Duplicate?
    var cancelled = false

    func decide(_ path: URL, numbered: URL) -> Duplicate {
        if let remembered = remembered { return remembered }
        return DispatchQueue.main.sync {
            let alert = NSAlert()
            alert.messageText = "同じ名前のワールドがあります"
            alert.informativeText = path.path
            let choices = NSPopUpButton(frame: NSRect(x: 0, y: 0, width: 380, height: 30), pullsDown: false)
            choices.addItems(withTitles: ["スキップ（推奨）", "連番を付けて保存　" + numbered.lastPathComponent,
                                          "既存ワールドをバックアップして再変換"])
            choices.selectItem(at: 0)
            alert.accessoryView = choices
            alert.showsSuppressionButton = true
            alert.suppressionButton?.title = "今回の変換で、以降の重複にも同じ処理を適用する"
            alert.addButton(withTitle: "決定")
            alert.addButton(withTitle: "変換を中止").keyEquivalent = "\u{1b}"
            guard alert.runModal() == .alertFirstButtonReturn else {
                self.cancelled = true
                return .cancel
            }
            let action = [Duplicate.skip, .number, .backup][choices.indexOfSelectedItem]
            if alert.suppressionButton?.state == .on { self.remembered = action }
            return action
        }
    }
}

func occupied(_ url: URL) -> Bool {
    files.fileExists(atPath: url.path) || (try? files.destinationOfSymbolicLink(atPath: url.path)) != nil
}

func checkWorld(_ url: URL) throws {
    let level = try url.appendingPathComponent("level.dat").resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey])
    let region = url.appendingPathComponent("region")
    guard try url.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink == false,
          level.isRegularFile == true, level.isSymbolicLink == false,
          try region.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink == false,
          isDirectory(region) else {
        throw ConversionError("保存先が通常のJava版ワールドではありません。 " + url.path)
    }
}

// Same-volume rename only. Never overwrite an entry created during conversion.
func moveExclusive(_ from: URL, _ to: URL) throws {
    guard renamex_np(from.path, to.path, UInt32(RENAME_EXCL)) == 0 else {
        throw NSError(domain: NSPOSIXErrorDomain, code: Int(errno),
                      userInfo: [NSFilePathErrorKey: to.path])
    }
}

func replaceWorld(_ output: URL, target: URL) throws -> URL {
    try checkWorld(target)
    let parent = target.deletingLastPathComponent()
    let root = parent.lastPathComponent.lowercased() == "saves" ? parent.deletingLastPathComponent() : parent
    let folder = root.appendingPathComponent("MC-Migrate-Backups")
    try files.createDirectory(at: folder, withIntermediateDirectories: true)
    guard try folder.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink == false else {
        throw ConversionError("バックアップ先がリンクです。")
    }
    let date = DateFormatter()
    date.locale = Locale(identifier: "en_US_POSIX")
    date.dateFormat = "yyyyMMdd_HHmmss"
    let base = target.lastPathComponent + "_" + date.string(from: Date())
    var backup = folder.appendingPathComponent(base)
    if occupied(backup) { backup = folder.appendingPathComponent(base + "_" + UUID().uuidString) }
    try moveExclusive(target, backup)
    do { try moveExclusive(output, target) }
    catch {
        do { try moveExclusive(backup, target) }
        catch { throw ConversionError("復元できません。元のワールドは \(backup.path) にあります。") }
        throw ConversionError("入れ替えに失敗し、元のワールドを復元しました。 " + error.localizedDescription)
    }
    return backup
}

func convert(_ world: World, engine: URL, replace: Bool, job: Progress, report: (String) -> Void) throws {
    let parent = world.output.deletingLastPathComponent()
    try files.createDirectory(at: parent, withIntermediateDirectories: true)
    try checkJob(job, at: parent)
    let work = parent.appendingPathComponent(".chunker-" + UUID().uuidString)
    try files.createDirectory(at: work, withIntermediateDirectories: false)
    defer {
        do { try files.removeItem(at: work) }
        catch { report("一時フォルダが残っています。 " + work.path) }
    }

    try Data("ok".utf8).write(to: work.appendingPathComponent("write-test"), options: .withoutOverwriting)
    var input = work.appendingPathComponent("input")
    let output = work.appendingPathComponent("output")
    let log = work.appendingPathComponent("conversion.log")
    if world.archive {
        try files.createDirectory(at: input, withIntermediateDirectories: false)
        try run(URL(fileURLWithPath: "/usr/bin/unzip"), ["-q", world.input.path, "-d", input.path], log: log, job: job)
        let walker = files.enumerator(at: input, includingPropertiesForKeys: [.isSymbolicLinkKey],
                                      options: .skipsHiddenFiles)
        var roots = [URL]()
        while let entry = walker?.nextObject() as? URL {
            try checkJob(job)
            if try entry.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink == true {
                throw ConversionError("アーカイブにシンボリックリンクが含まれています。")
            }
            if entry.lastPathComponent == "level.dat" {
                let folder = entry.deletingLastPathComponent()
                if isWorld(folder, storage: "db") { roots.append(folder) }
            }
        }
        guard roots.count == 1 else { throw ConversionError("ワールドが1個必要です。") }
        input = roots[0]
    } else {
        try copyWorld(world.input, to: input, job: job)
    }

    report("Java版へ変換中…")
    try run(engine, ["-i", input.path, "-f", "JAVA_1_21_4", "-o", output.path], log: log, job: job)
    guard isWorld(output, storage: "region") else { throw ConversionError("変換結果が見つかりません。") }
    try checkJob(job)
    if replace {
        let backup = try replaceWorld(output, target: world.output)
        report("バックアップ " + backup.path)
    } else {
        try moveExclusive(output, world.output)
    }
}

@discardableResult
func batch(_ source: URL, classroom: Bool, destination: URL?, engine: URL,
           policy: DuplicatePolicy? = nil, job: Progress = Progress(totalUnitCount: 1), report: (String) -> Void) throws -> Int {
    var failed = 0
    let worlds = try discover(source, classroom: classroom, destination: destination, job: job,
                              failures: &failed, report: report)
    guard !worlds.isEmpty else { throw ConversionError("対象のワールドがありません。") }
    let names = Dictionary(grouping: worlds, by: { $0.output.path.precomposedStringWithCanonicalMapping.lowercased() })
    var done = 0
    var skipped = 0
    for (index, original) in worlds.enumerated() {
        try checkJob(job)
        report("[\(index + 1)/\(worlds.count)] \(original.input.path)")
        var world = original
        do {
            guard names[world.output.path.precomposedStringWithCanonicalMapping.lowercased()]?.count == 1 else {
                throw ConversionError("同じ保存先になるワールドがあります。")
            }
            let parent = world.output.deletingLastPathComponent()
            if occupied(parent), try parent.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink != false {
                throw ConversionError("保存先がリンクです。")
            }
            var replace = false
            if occupied(world.output) {
                try checkWorld(world.output)
                var index = 2
                var numbered: URL
                repeat {
                    numbered = parent.appendingPathComponent(world.output.lastPathComponent + " (\(index))")
                    index += 1
                } while occupied(numbered) || names[numbered.path.precomposedStringWithCanonicalMapping.lowercased()] != nil
                switch policy?.decide(world.output, numbered: numbered) ?? .skip {
                case .skip:
                    skipped += 1
                    report("既存のためスキップ \(world.output.path)")
                    continue
                case .cancel:
                    report("変換を中止しました。")
                    return failed
                case .number:
                    world = World(input: world.input, output: numbered, archive: world.archive)
                case .backup:
                    let target = world.output.resolvingSymlinksInPath().standardizedFileURL.path.lowercased()
                    for item in worlds {
                        let input = item.input.resolvingSymlinksInPath().standardizedFileURL.path.lowercased()
                        if input == target || input.hasPrefix(target + "/") {
                            throw ConversionError("変換元を含むワールドは入れ替えできません。")
                        }
                    }
                    replace = true
                }
            }
            report("変換中 \(world.input.path)")
            try convert(world, engine: engine, replace: replace, job: job, report: report)
            done += 1
            report("完了 \(world.output.path)")
        } catch is Stopped { throw Stopped() }
        catch {
            failed += 1
            report("失敗 \(world.input.path) — \(error.localizedDescription)")
        }
    }
    report("変換 \(done) 件 / スキップ \(skipped) 件 / 失敗 \(failed) 件")
    return failed
}

final class Launcher: NSObject, NSApplicationDelegate, NSWindowDelegate {
    let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 760, height: 485),
                          styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
    let sourceMode = NSPopUpButton()
    let destinationMode = NSPopUpButton()
    let sourceBrowse = NSButton(title: "参照…", target: nil, action: nil)
    let destinationBrowse = NSButton(title: "参照…", target: nil, action: nil)
    let start = NSButton(title: "変換する", target: nil, action: nil)
    let sourceLabel = NSTextField(wrappingLabelWithString: "")
    let destinationLabel = NSTextField(wrappingLabelWithString: "")
    let log = NSTextView()
    var inputs = [Int: URL]()
    var custom: URL?
    var busy = false
    var job = Progress(totalUnitCount: 1)
    var closing = false
    var timer: Timer?
    let stopButton = NSButton(title: "中止", target: nil, action: nil)
    let openButton = NSButton(title: "保存先を開く", target: nil, action: nil)
    let elapsed = NSTextField(labelWithString: "")

    private func installMenu() {
        let bar = NSMenu()
        let appItem = NSMenuItem()
        bar.addItem(appItem)
        let menu = NSMenu(title: "MC-Migrate")
        appItem.submenu = menu
        menu.addItem(withTitle: "License…", action: #selector(showLicense), keyEquivalent: "").target = self
        menu.addItem(.separator())
        menu.addItem(withTitle: "MC-Migrate を隠す", action: #selector(NSApplication.hide(_:)), keyEquivalent: "h")
        menu.addItem(withTitle: "MC-Migrate を終了", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        let edit = NSMenuItem()
        bar.addItem(edit)
        let commands = NSMenu(title: "編集")
        edit.submenu = commands
        commands.addItem(withTitle: "コピー", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        commands.addItem(withTitle: "すべて選択", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        NSApp.mainMenu = bar
    }

    @objc private func showLicense() {
        func read(_ name: String) -> String {
            guard let url = Bundle.main.url(forResource: name, withExtension: "txt"),
                  let text = try? String(contentsOf: url, encoding: .utf8) else {
                return "\(name).txt を読み込めません。"
            }
            return text
        }
        let alert = NSAlert()
        alert.messageText = "License"
        let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: 520, height: 340))
        scroll.hasVerticalScroller = true
        let text = NSTextView(frame: NSRect(origin: .zero, size: scroll.contentSize))
        text.isEditable = false
        text.isSelectable = true
        text.isVerticallyResizable = true
        text.autoresizingMask = [.width]
        text.textContainer?.widthTracksTextView = true
        text.textContainerInset = NSSize(width: 8, height: 8)
        text.font = .systemFont(ofSize: 13)
        text.string = "Chunker\n\n" + read("Chunker-LICENSE") + "\n\nMC-Migrate\n\n" + read("LICENSE")
        scroll.documentView = text
        alert.accessoryView = scroll
        alert.addButton(withTitle: "閉じる")
        alert.runModal()
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        installMenu()
        window.title = "MC-Migrate | Java版 1.21.4"
        window.delegate = self
        sourceMode.addItems(withTitles: ["教育版のワールドを自動で探す", "教育版の保存フォルダを選ぶ", "生徒のフォルダが並ぶ場所を選ぶ"])
        destinationMode.addItems(withTitles: ["Java版の標準フォルダに保存", "保存フォルダを選ぶ", "変換元に応じて保存"])
        sourceMode.target = self
        sourceMode.action = #selector(refresh)
        destinationMode.target = self
        destinationMode.action = #selector(refresh)
        sourceBrowse.target = self
        sourceBrowse.action = #selector(pickSource)
        destinationBrowse.target = self
        destinationBrowse.action = #selector(pickDestination)
        stopButton.target = self
        stopButton.action = #selector(stopJob)
        openButton.target = self
        openButton.action = #selector(openDestination)
        start.target = self
        start.action = #selector(begin)
        start.keyEquivalent = "\r"
        log.isEditable = false
        log.font = .monospacedSystemFont(ofSize: 12, weight: .regular)
        log.textColor = .textColor
        log.backgroundColor = .textBackgroundColor
        let scroll = NSScrollView()
        scroll.documentView = log
        scroll.hasVerticalScroller = true
        scroll.borderType = .bezelBorder
        log.isVerticallyResizable = true
        log.autoresizingMask = [.width]
        log.textContainer?.widthTracksTextView = true

        let views: [(NSView, CGFloat, CGFloat, CGFloat, CGFloat)] = [
            (NSTextField(labelWithString: "変換元"), 20, 446, 90, 20),
            (sourceMode, 20, 411, 620, 30), (sourceBrowse, 650, 411, 90, 30),
            (sourceLabel, 24, 367, 712, 40),
            (NSTextField(labelWithString: "保存先"), 20, 341, 90, 20),
            (destinationMode, 20, 306, 620, 30), (destinationBrowse, 650, 306, 90, 30),
            (destinationLabel, 24, 259, 712, 42),
            (start, 20, 220, 130, 32), (stopButton, 155, 220, 90, 32),
            (openButton, 250, 220, 140, 32), (elapsed, 400, 225, 300, 20),
            (scroll, 20, 20, 720, 190)
        ]
        for (view, x, y, width, height) in views {
            view.frame = NSRect(x: x, y: y, width: width, height: height)
            window.contentView?.addSubview(view)
        }
        refresh()
        window.center()
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }
    private func allowClose() -> Bool {
        if !busy { return true }
        if !closing {
            let alert = NSAlert()
            alert.messageText = "変換を中止して終了しますか？"
            alert.addButton(withTitle: "続ける")
            alert.addButton(withTitle: "中止して終了")
            if alert.runModal() == .alertSecondButtonReturn {
                if !busy { return true }
                closing = true
                stopJob()
            }
        }
        return false
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        allowClose() ? .terminateNow : .terminateCancel
    }
    func windowShouldClose(_ sender: NSWindow) -> Bool { allowClose() }

    @objc func stopJob() {
        job.cancel()
        stopButton.isEnabled = false
        append("中止しています…")
    }

    @objc func openDestination() {
        let folder: URL?
        switch destinationMode.indexOfSelectedItem {
        case 0: folder = saves
        case 1: folder = custom
        default: folder = sourceMode.indexOfSelectedItem == 2 ? sources.first : documents.appendingPathComponent(edition)
        }
        guard let url = folder, isDirectory(url) else { append("保存先はまだ作成されていません。"); return }
        NSWorkspace.shared.open(url)
    }

    var sources: [URL] {
        let index = sourceMode.indexOfSelectedItem
        if index == 0 { return educationPaths.filter(isDirectory) }
        return inputs[index].map { [$0] } ?? []
    }

    @objc func refresh() {
        let paths = sources.map(\.path)
        sourceLabel.stringValue = paths.isEmpty ? "フォルダを選んでください。教育版は閉じてから変換してください。" : paths.joined(separator: "\n")
        sourceBrowse.isEnabled = !busy && sourceMode.indexOfSelectedItem != 0
        destinationBrowse.isEnabled = !busy && destinationMode.indexOfSelectedItem == 1
        switch destinationMode.indexOfSelectedItem {
        case 0: destinationLabel.stringValue = saves.path
        case 1: destinationLabel.stringValue = custom?.path ?? "保存フォルダを選んでください。"
        default: destinationLabel.stringValue = sourceMode.indexOfSelectedItem == 2
                ? "各生徒フォルダ内の \(edition)" : documents.appendingPathComponent(edition).path
        }
        stopButton.isEnabled = busy && !job.isCancelled
        openButton.isEnabled = !busy
        start.isEnabled = !busy && !paths.isEmpty && (destinationMode.indexOfSelectedItem != 1 || custom != nil)
    }

    func choose(allowFile: Bool = false) -> URL? {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = allowFile
        panel.canCreateDirectories = true
        return panel.runModal() == .OK ? panel.url : nil
    }

    @objc func pickSource() {
        if let chosen = choose(allowFile: sourceMode.indexOfSelectedItem == 1) { inputs[sourceMode.indexOfSelectedItem] = chosen }
        refresh()
    }

    @objc func pickDestination() {
        if let chosen = choose() { custom = chosen }
        refresh()
    }

    @objc func begin() {
        let sourceFolders = sources
        let classroom = sourceMode.indexOfSelectedItem == 2
        let destination: URL? = destinationMode.indexOfSelectedItem == 0 ? saves
            : destinationMode.indexOfSelectedItem == 1 ? custom : nil
        let engine = Bundle.main.bundleURL.appendingPathComponent("Contents/Helpers/chunker-cli.app/Contents/MacOS/chunker-cli")
        guard files.isExecutableFile(atPath: engine.path) else {
            log.string = "同梱のChunkerを起動できません。"
            return
        }
        job = Progress(totalUnitCount: 1)
        let current = job
        let started = ProcessInfo.processInfo.systemUptime
        elapsed.stringValue = "00:00:00"
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in
            let seconds = Int(ProcessInfo.processInfo.systemUptime - started)
            self?.elapsed.stringValue = String(format: "%02d:%02d:%02d", seconds / 3600, seconds / 60 % 60, seconds % 60)
        }
        busy = true
        sourceMode.isEnabled = false
        destinationMode.isEnabled = false
        log.string = "変換元と保存先を確認中…\n"
        refresh()
        DispatchQueue.global(qos: .userInitiated).async {
            let policy = DuplicatePolicy()
            for source in sourceFolders {
                if policy.cancelled || current.isCancelled { break }
                do {
                    try batch(source, classroom: classroom, destination: destination, engine: engine, policy: policy, job: current) {
                        self.append($0)
                    }
                } catch is Stopped { break }
                catch { self.append("失敗 \(source.path) — \(error.localizedDescription)") }
            }
            DispatchQueue.main.async {
                self.timer?.invalidate()
                self.timer = nil
                if current.isCancelled { self.append("変換を中止しました。保存済みの結果は残っています。") }
                self.busy = false
                self.sourceMode.isEnabled = true
                self.destinationMode.isEnabled = true
                self.refresh()
                if self.closing { self.window.close() }
            }
        }
    }

    func append(_ line: String) {
        DispatchQueue.main.async {
            let paragraph = NSAttributedString(string: line + "\n", attributes: [
                .foregroundColor: NSColor.textColor,
                .font: NSFont.monospacedSystemFont(ofSize: 12, weight: .regular)
            ])
            self.log.textStorage?.append(paragraph)
            self.log.scrollToEndOfDocument(nil)
        }
    }
}

let arguments = CommandLine.arguments
if arguments.count == 6 && arguments[1] == "--convert" {
    do {
        let failures = try batch(URL(fileURLWithPath: arguments[2]), classroom: arguments[3] == "classroom",
                                 destination: arguments[4].isEmpty ? nil : URL(fileURLWithPath: arguments[4]),
                                 engine: URL(fileURLWithPath: arguments[5]), report: { print($0) })
        exit(failures == 0 ? 0 : 1)
    } catch {
        fputs(error.localizedDescription + "\n", stderr)
        exit(1)
    }
}

let app = NSApplication.shared
let launcher = Launcher()
app.setActivationPolicy(.regular)
app.delegate = launcher
app.run()
