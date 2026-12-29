// Vitrail pour macOS 13 et plus. Un seul fichier, aucune dépendance. Seul accès réseau : la recherche de mises à jour.
import AVFoundation
import CryptoKit
import QuickLookThumbnailing
import ServiceManagement
import SwiftUI
import UniformTypeIdentifiers

// MARK: - Fonds

/// Plus petit rectangle au format de la source qui couvre tout l'écran, centré.
func couvrir(_ source: CGSize, _ ecran: CGSize) -> CGRect {
    let k = max(ecran.width / source.width, ecran.height / source.height)
    let t = CGSize(width: source.width * k, height: source.height * k)
    return CGRect(x: (ecran.width - t.width) / 2, y: (ecran.height - t.height) / 2, width: t.width, height: t.height)
}

/// Une fenêtre sans bord, posée juste au-dessus du papier peint et sous les icônes.
@MainActor final class Mur: NSWindow {
    init(_ ecran: NSRect) {
        super.init(contentRect: ecran, styleMask: .borderless, backing: .buffered, defer: false)
        setFrame(ecran, display: false)
        level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopWindow)) + 1)
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        ignoresMouseEvents = true
        isReleasedWhenClosed = false
        backgroundColor = .black
        let vue = NSView(frame: NSRect(origin: .zero, size: ecran.size))
        vue.wantsLayer = true
        contentView = vue
    }
}

/// Un fond étalé sur un ou plusieurs écrans. macOS n'affiche pas une fenêtre à cheval sur deux écrans :
/// chacun a la sienne, et toutes montrent leur part de la même lecture.
@MainActor final class Affichage {
    private let murs: [Mur]
    private var lecteur: AVQueuePlayer?
    private var boucle: AVPlayerLooper?
    private var suivis: [NSObjectProtocol] = []
    private var etat: NSKeyValueObservation?

    init(_ ecrans: [NSRect], _ fichier: URL, image: Bool, erreur: @escaping @MainActor (String) -> Void) {
        murs = ecrans.map(Mur.init)
        let zone = ecrans.reduce(CGRect.null) { $0.union($1) }

        if image {
            guard let i = NSImage(contentsOf: fichier), i.size.width > 0 else {
                erreur("Cette image est illisible. Essaie un JPG ou un PNG.")
                return
            }
            for m in murs {
                let v = NSImageView(frame: couvrir(i.size, zone.size).offsetBy(dx: zone.minX - m.frame.minX, dy: zone.minY - m.frame.minY))
                v.imageScaling = .scaleAxesIndependently
                v.animates = true
                v.image = i
                m.contentView?.addSubview(v)
            }
        } else {
            let element = AVPlayerItem(url: fichier)
            let l = AVQueuePlayer()
            l.isMuted = true
            l.preventsDisplaySleepDuringVideoPlayback = false
            boucle = AVPlayerLooper(player: l, templateItem: element)
            lecteur = l
            etat = boucle?.observe(\.status) { b, _ in
                guard b.status == .failed else { return }
                Task { @MainActor in erreur("macOS ne sait pas lire cette vidéo. Essaie un fichier MP4 ou MOV.") }
            }
            for m in murs {
                let calque = AVPlayerLayer(player: l)
                calque.videoGravity = .resizeAspectFill
                calque.frame = zone.offsetBy(dx: -m.frame.minX, dy: -m.frame.minY)
                m.contentView?.layer?.addSublayer(calque)
                // Écrans entièrement couverts = rien à voir, donc rien à décoder.
                suivis.append(NotificationCenter.default.addObserver(
                    forName: NSWindow.didChangeOcclusionStateNotification, object: m, queue: .main) { [weak self] _ in
                        MainActor.assumeIsolated { self?.accorder() }
                    })
            }
        }
        murs.forEach { $0.orderFront(nil) }
        accorder()
    }

    private func accorder() {
        if murs.contains(where: { $0.occlusionState.contains(.visible) }) { lecteur?.play() } else { lecteur?.pause() }
    }

    func fermer() {
        suivis.forEach(NotificationCenter.default.removeObserver)
        etat = nil
        lecteur?.pause()
        boucle?.disableLooping()
        murs.forEach { $0.close() }
    }
}

extension NSScreen {
    /// Identifiant qui reste le même quand l'écran est débranché puis rebranché.
    var cle: String {
        let n = deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? CGDirectDisplayID ?? 0
        guard let u = CGDisplayCreateUUIDFromDisplayID(n)?.takeRetainedValue() else { return String(n) }
        return CFUUIDCreateString(nil, u) as String
    }
}

@MainActor final class Murs: ObservableObject {
    @Published var ecrans = NSScreen.screens
    @Published var choix = UserDefaults.standard.dictionary(forKey: "fonds") as? [String: String] ?? [:]
    @Published var problemes: [String: String] = [:]
    @Published var bibliotheque = UserDefaults.standard.stringArray(forKey: "bibliotheque") ?? [] {
        didSet { UserDefaults.standard.set(bibliotheque, forKey: "bibliotheque") }
    }
    /// Écrans qui se partagent un seul fond.
    @Published var etendus = UserDefaults.standard.stringArray(forKey: "etendus") ?? [] {
        didSet { UserDefaults.standard.set(etendus, forKey: "etendus") }
    }
    private var affiches: [String: Affichage] = [:]   // rangés sous le premier écran du groupe

    /// Les écrans qui partagent le fond de celui-ci, lui compris, même débranchés.
    func groupe(_ cle: String) -> [String] { etendus.contains(cle) && etendus.count > 1 ? etendus : [cle] }

    /// La surface sur laquelle s'étale le fond de cet écran.
    func zone(_ ecran: NSScreen) -> CGRect {
        let g = groupe(ecran.cle)
        return ecrans.filter { g.contains($0.cle) }.map(\.frame).reduce(ecran.frame) { $0.union($1) }
    }

    /// Le nouvel écran prend le fond du groupe ; celui qui en sort garde ce fond, pour lui seul.
    func etendre(_ cle: String, _ oui: Bool) {
        etendus.removeAll { $0 == cle }
        if oui {
            etendus.append(cle)
            if let modele = etendus.first(where: { choix[$0] != nil }) { poser(groupe(cle), choix[modele]) }
        }
        toutAfficher()
    }

    private func poser(_ cles: [String], _ chemin: String?) {
        for c in cles { choix[c] = chemin }
        UserDefaults.standard.set(choix, forKey: "fonds")
    }

    func choisir(_ cle: String, _ fichier: URL?) {
        poser(groupe(cle), fichier?.path)
        if let fichier { ajouter([fichier]) }
        afficher(cle)
    }

    func ajouter(_ fichiers: [URL]) {
        let neufs = fichiers.map(\.path).filter { !bibliotheque.contains($0) }
        if !neufs.isEmpty { bibliotheque.insert(contentsOf: neufs, at: 0) }
    }

    func toutAfficher() {
        ecrans = NSScreen.screens
        affiches.values.forEach { $0.fermer() }
        affiches = [:]
        problemes = [:]
        Set(choix.keys.map { groupe($0)[0] }).forEach(afficher)
    }

    private func afficher(_ cle: String) {
        let g = groupe(cle)
        affiches.removeValue(forKey: g[0])?.fermer()
        let signaler: @MainActor (String?) -> Void = { [weak self] m in g.forEach { self?.problemes[$0] = m } }
        signaler(nil)
        let presents = ecrans.filter { g.contains($0.cle) }.map(\.frame)
        guard !presents.isEmpty, let chemin = choix[cle] else { return }
        guard FileManager.default.fileExists(atPath: chemin) else {
            signaler("Fichier introuvable. Choisis-le à nouveau.")
            return
        }
        let url = URL(fileURLWithPath: chemin)
        let image = UTType(filenameExtension: url.pathExtension)?.conforms(to: .image) ?? false
        affiches[g[0]] = Affichage(presents, url, image: image, erreur: signaler)
    }
}

// MARK: - Réglages

struct Reglages: View {
    @ObservedObject var murs: Murs
    @State private var choisi = NSScreen.screens.first?.cle ?? ""
    @State private var aRetirer: String?
    @State private var demarrage = SMAppService.mainApp.status == .enabled

    private var ecran: NSScreen? { murs.ecrans.first { $0.cle == choisi } ?? murs.ecrans.first }

    var body: some View {
        VStack(spacing: 20) {
            VStack(spacing: 14) {
                maquette.frame(width: 560, height: 190)
                if murs.ecrans.count > 1 {
                    HStack(spacing: 8) {
                        Text("Étendre le fond sur").fixedSize()
                        ForEach(murs.ecrans, id: \.cle) { e in
                            Toggle(e.localizedName, isOn: Binding(get: { murs.etendus.contains(e.cle) }, set: { murs.etendre(e.cle, $0) }))
                                .toggleStyle(.button).lineLimit(1)
                                .accessibilityLabel("Étendre le fond sur \(e.localizedName)")
                        }
                    }
                    .frame(maxWidth: 560)
                    .help("Un seul fond, étalé sur les écrans choisis. Les autres gardent le leur.")
                }
            }
                .padding(16)
                .background(Color.primary.opacity(0.05), in: RoundedRectangle(cornerRadius: 16, style: .continuous))

            HStack(spacing: 8) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(ecran?.localizedName ?? "Aucun écran").font(.title3.weight(.semibold))
                    Text(description).foregroundStyle(.secondary).lineLimit(2)
                }
                Spacer()
                if let c = ecran?.cle, murs.choix[c] != nil {
                    Button("Retirer le fond") { murs.choisir(c, nil) }
                }
            }
            .controlSize(.large)
            .frame(minHeight: 36)
            .padding(.horizontal, 4)

            ScrollView {
                LazyVGrid(columns: Array(repeating: GridItem(.fixed(126), spacing: 10), count: 4), spacing: 10) {
                    Button(action: ouvrir) {
                        Image(systemName: "plus").font(.title2).frame(width: 126, height: 76)
                            .background(Color.primary.opacity(0.08), in: RoundedRectangle(cornerRadius: 8, style: .continuous))
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel("Ajouter des vidéos ou des images")
                    ForEach(murs.bibliotheque, id: \.self) { f in
                        Fond(fichier: f, actif: ecran.map { murs.choix[$0.cle] == f } ?? false) {
                            if let c = ecran?.cle { murs.choisir(c, URL(fileURLWithPath: f)) }
                        } retirer: { aRetirer = f }
                    }
                }
                .padding(14)
            }
            .frame(width: 592, height: 200)
            .background(Color.primary.opacity(0.05), in: RoundedRectangle(cornerRadius: 16, style: .continuous))
            .dropDestination(for: URL.self) { urls, _ in murs.ajouter(urls.filter(\.isFileURL)); return true }
            .alert("Retirer ce fond de la bibliothèque ?", isPresented: Binding(get: { aRetirer != nil }, set: { if !$0 { aRetirer = nil } })) {
                Button("Retirer", role: .destructive) { murs.bibliotheque.removeAll { $0 == aRetirer }; aRetirer = nil }
                Button("Annuler", role: .cancel) { aRetirer = nil }
            } message: { Text("Le fichier reste sur ton ordinateur.") }

            Toggle(isOn: Binding(get: { demarrage }, set: regler)) {
                Text("Ouvrir au démarrage").frame(maxWidth: .infinity, alignment: .leading)
            }
            .toggleStyle(.switch)
            .padding(.horizontal, 16).padding(.vertical, 12)
            .background(Color.primary.opacity(0.05), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        }
        .padding(24)
        .fixedSize()
    }

    private var description: String {
        guard let c = ecran?.cle else { return "" }
        if let p = murs.problemes[c] { return p }
        if murs.etendus == [c] && murs.ecrans.count > 1 { return "Choisis au moins un autre écran pour étendre le fond." }
        return murs.choix[c].map { ($0 as NSString).lastPathComponent + (murs.groupe(c).count > 1 ? ", étendu" : "") } ?? "Choisis un fond ci-dessous, ou dépose un fichier sur l'écran."
    }

    /// Les écrans, disposés comme sur le bureau.
    private var maquette: some View {
        GeometryReader { g in
            let tout = murs.ecrans.map(\.frame).reduce(CGRect.null) { $0.union($1) }
            let k = min(g.size.width / max(tout.width, 1), g.size.height / max(tout.height, 1))
            ForEach(murs.ecrans, id: \.cle) { e in
                Tuile(nom: e.localizedName, fichier: murs.choix[e.cle], cadre: e.frame, zone: murs.zone(e), actif: e.cle == ecran?.cle) { choisi = e.cle } deposer: {
                    choisi = e.cle
                    murs.choisir(e.cle, $0)
                }
                .frame(width: e.frame.width * k, height: e.frame.height * k)
                .position(x: (e.frame.midX - tout.midX) * k + g.size.width / 2,
                          y: (tout.midY - e.frame.midY) * k + g.size.height / 2)
            }
        }
    }

    private func ouvrir() {
        let p = NSOpenPanel()
        p.allowedContentTypes = [.movie, .image]
        p.allowsMultipleSelection = true
        if p.runModal() == .OK { murs.ajouter(p.urls) }
    }

    private func regler(_ oui: Bool) {
        do { if oui { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } }
        catch { SMAppService.openSystemSettingsLoginItems() }
        demarrage = SMAppService.mainApp.status == .enabled
    }
}

struct Tuile: View {
    let nom: String, fichier: String?, cadre: CGRect, zone: CGRect, actif: Bool
    let choisir: () -> Void
    let deposer: (URL) -> Void
    @State private var vignette: NSImage?

    var body: some View {
        Button(action: choisir) {
            Color(white: 0.23)
                .overlay {
                    if let v = vignette {
                        GeometryReader { g in   // la part du fond visible sur cet écran
                            let r = couvrir(v.size, zone.size), kx = g.size.width / cadre.width, ky = g.size.height / cadre.height
                            Image(nsImage: v).resizable().frame(width: r.width * kx, height: r.height * ky)
                                .position(x: (r.midX + zone.minX - cadre.minX) * kx, y: (r.midY + cadre.maxY - zone.maxY) * ky)
                        }
                    }
                }
                .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
                .padding(3)
                .background(Color(white: 0.11), in: RoundedRectangle(cornerRadius: 7, style: .continuous))
                .padding(5)
                .overlay { RoundedRectangle(cornerRadius: 11, style: .continuous).strokeBorder(actif ? Color.accentColor : .clear, lineWidth: 3) }
                .overlay(alignment: .bottom) {
                    Text(nom).font(.caption).foregroundStyle(.white).lineLimit(1)
                        .padding(.horizontal, 8).padding(.vertical, 2)
                        .background(.black.opacity(0.7), in: Capsule()).padding(16)
                }
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(nom)
        .accessibilityAddTraits(actif ? .isSelected : [])
        .dropDestination(for: URL.self) { urls, _ in
            guard let u = urls.first, u.isFileURL else { return false }
            deposer(u)
            return true
        }
        .task(id: fichier) { vignette = await miniature(fichier) }
    }
}

func miniature(_ fichier: String?) async -> NSImage? {
    guard let fichier else { return nil }
    let r = QLThumbnailGenerator.Request(fileAt: URL(fileURLWithPath: fichier),
        size: CGSize(width: 600, height: 600), scale: 1, representationTypes: .thumbnail)
    return try? await QLThumbnailGenerator.shared.generateBestRepresentation(for: r).nsImage
}

/// Une vignette de la bibliothèque.
struct Fond: View {
    let fichier: String, actif: Bool
    let choisir: () -> Void, retirer: () -> Void
    @State private var vignette: NSImage?

    var body: some View {
        Button(action: choisir) {
            Color(white: 0.23)
                .overlay { if let v = vignette { Image(nsImage: v).resizable().scaledToFill() } }
                .frame(width: 126, height: 76)
                .clipShape(RoundedRectangle(cornerRadius: 8, style: .continuous))
                .overlay { RoundedRectangle(cornerRadius: 10, style: .continuous).inset(by: -3).strokeBorder(actif ? Color.accentColor : .clear, lineWidth: 3) }
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help((fichier as NSString).lastPathComponent)
        .accessibilityLabel((fichier as NSString).lastPathComponent)
        .accessibilityAddTraits(actif ? .isSelected : [])
        .overlay(alignment: .topTrailing) {
            Button(action: retirer) {
                Image(systemName: "xmark").font(.system(size: 9, weight: .bold)).foregroundStyle(.white)
                    .frame(width: 20, height: 20).background(.black.opacity(0.7), in: Circle()).padding(5)
            }
            .buttonStyle(.plain)
            .accessibilityLabel("Retirer de la bibliothèque")
        }
        .task(id: fichier) { vignette = await miniature(fichier) }
    }
}

// MARK: - Mise à jour

/// Installe seul les nouvelles versions publiées sur GitHub. Aucune donnée n'est envoyée.
enum MiseAJour {
    static let depot = "youcefKNL/vitrail"
    struct Publication: Decodable {
        struct Fichier: Decodable { let name: String, browser_download_url: URL, digest: String? }
        let tag_name: String, assets: [Fichier]
    }

    /// Lien et empreinte SHA-256 de la nouvelle version, ou nil si Vitrail est à jour.
    static func lire(_ json: Data, _ actuelle: String) throws -> (URL, String)? {
        let p = try JSONDecoder().decode(Publication.self, from: json)
        guard p.tag_name.dropFirst().compare(actuelle, options: .numeric) == .orderedDescending,
              let f = p.assets.first(where: { $0.name == "Vitrail-Mac.dmg" }), let d = f.digest, d.hasPrefix("sha256:"),
              f.browser_download_url.absoluteString.hasPrefix("https://github.com/\(depot)/releases/download/") else { return nil }
        return (f.browser_download_url, String(d.dropFirst(7)))
    }

    /// Remplace l'appli sur le disque. Vrai si une nouvelle version attend d'être relancée.
    static func installer() async throws -> Bool {
        let app = Bundle.main.bundleURL, fm = FileManager.default
        // Ouverte depuis l'image disque, ou isolée par macOS : rien à remplacer.
        guard fm.isWritableFile(atPath: app.deletingLastPathComponent().path), !app.path.contains("/AppTranslocation/") else { return false }
        let actuelle = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0"
        let reseau = URLSession(configuration: .ephemeral)
        let (json, _) = try await reseau.data(from: URL(string: "https://api.github.com/repos/\(depot)/releases/latest")!)
        guard let (lien, empreinte) = try lire(json, actuelle) else { return false }

        let dossier = try fm.url(for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: app, create: true)
        defer { try? fm.removeItem(at: dossier) }
        let dmg = dossier.appendingPathComponent("maj.dmg"), volume = dossier.appendingPathComponent("volume")
        let neuve = dossier.appendingPathComponent("Vitrail.app")
        let (recu, _) = try await reseau.download(from: lien)
        try fm.moveItem(at: recu, to: dmg)
        let somme = SHA256.hash(data: try Data(contentsOf: dmg)).map { String(format: "%02x", $0) }.joined()
        guard somme == empreinte.lowercased() else { throw CocoaError(.fileReadCorruptFile) }
        try lancer("/usr/bin/hdiutil", "attach", dmg.path, "-nobrowse", "-readonly", "-mountpoint", volume.path)
        defer { try? lancer("/usr/bin/hdiutil", "detach", volume.path, "-force") }
        try lancer("/usr/bin/ditto", volume.appendingPathComponent("Vitrail.app").path, neuve.path)
        try lancer("/usr/bin/codesign", "--verify", "--deep", neuve.path)
        _ = try fm.replaceItemAt(app, withItemAt: neuve)
        return true
    }

    private static func lancer(_ outil: String, _ args: String...) throws {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: outil)
        p.arguments = args
        p.standardOutput = FileHandle.nullDevice
        try p.run()
        p.waitUntilExit()
        if p.terminationStatus != 0 { throw CocoaError(.executableLoad) }
    }

    /// Un petit script attend la fin de Vitrail, puis ouvre la nouvelle version sans sa fenêtre.
    @MainActor static func relancer() {
        UserDefaults.standard.set(SMAppService.mainApp.status == .enabled, forKey: "remettreAuDemarrage")
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/sh")
        p.arguments = ["-c", "while kill -0 $0 2>/dev/null; do sleep 0.2; done; open -g \"$1\" --args --demarrage",
                       String(ProcessInfo.processInfo.processIdentifier), Bundle.main.bundlePath]
        if (try? p.run()) != nil { NSApp.terminate(nil) }
    }
}

// MARK: - Application

@main @MainActor final class Vitrail: NSObject, NSApplicationDelegate {
    private let murs = Murs()
    private var icone: NSStatusItem?
    private var fenetre: NSWindow?

    static func main() {
        if CommandLine.arguments.contains("--verifier") { verifier(); return }
        let app = NSApplication.shared, delegue = Vitrail()
        app.delegate = delegue
        app.setActivationPolicy(.accessory)
        withExtendedLifetime(delegue) { app.run() }
    }

    func applicationDidFinishLaunching(_ n: Notification) {
        let e = NSAppleEventManager.shared().currentAppleEvent
        let alOuverture = e?.eventID == kAEOpenApplication
            && e?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem

        let menu = NSMenu()
        menu.addItem(withTitle: "Ouvrir Vitrail", action: #selector(ouvrir), keyEquivalent: "").target = self
        menu.addItem(withTitle: "Quitter Vitrail", action: #selector(NSApplication.terminate), keyEquivalent: "q")
        icone = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        icone?.button?.image = NSImage(systemSymbolName: "rectangle.split.2x2", accessibilityDescription: "Vitrail")
        icone?.menu = menu

        // Menu invisible, mais nécessaire à ⌘W et ⌘Q.
        let barre = NSMenu(), app = NSMenuItem(), sous = NSMenu()
        sous.addItem(withTitle: "Fermer", action: #selector(NSWindow.performClose), keyEquivalent: "w")
        sous.addItem(withTitle: "Quitter Vitrail", action: #selector(NSApplication.terminate), keyEquivalent: "q")
        app.submenu = sous
        barre.addItem(app)
        NSApp.mainMenu = barre

        // Au premier lancement seulement : ensuite, c'est l'utilisateur qui décide.
        if !UserDefaults.standard.bool(forKey: "dejaLance") {
            try? SMAppService.mainApp.register()
            UserDefaults.standard.set(true, forKey: "dejaLance")
        }
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification,
            object: nil, queue: .main) { [murs] _ in MainActor.assumeIsolated { murs.toutAfficher() } }
        murs.toutAfficher()
        if !alOuverture && !CommandLine.arguments.contains("--demarrage") { ouvrir() }

        // macOS peut oublier l'ouverture au démarrage quand l'appli est remplacée.
        if UserDefaults.standard.bool(forKey: "remettreAuDemarrage") {
            if SMAppService.mainApp.status != .enabled { try? SMAppService.mainApp.register() }
            UserDefaults.standard.removeObject(forKey: "remettreAuDemarrage")
        }
        Task { @MainActor in
            var attente = 30.0
            while true {
                try? await Task.sleep(nanoseconds: UInt64(attente * 1e9))
                do {
                    if try await MiseAJour.installer() {
                        while fenetre?.isVisible == true { try? await Task.sleep(nanoseconds: 60_000_000_000) }
                        MiseAJour.relancer()
                        return
                    }
                    attente = 6 * 3600
                } catch {   // pas d'internet, GitHub occupé : nouvel essai plus tard
                    NSLog("Mise à jour remise à plus tard : %@", String(describing: error))
                    attente = 600
                }
            }
        }
    }

    func applicationShouldHandleReopen(_ s: NSApplication, hasVisibleWindows v: Bool) -> Bool { ouvrir(); return false }

    @objc private func ouvrir() {
        if fenetre == nil {
            let vue = NSHostingController(rootView: Reglages(murs: murs))
            let f = NSWindow(contentViewController: vue)
            f.title = "Vitrail"
            f.styleMask = [.titled, .closable, .miniaturizable]
            f.isReleasedWhenClosed = false
            f.setContentSize(vue.view.fittingSize)   // sinon le centrage se fait sur une taille nulle
            f.center()
            fenetre = f
        }
        NSApp.activate(ignoringOtherApps: true)
        fenetre?.makeKeyAndOrderFront(nil)
    }

    private static func verifier() {
        for (s, e) in [(CGSize(width: 1920, height: 1080), CGSize(width: 720, height: 2560)),
                       (CGSize(width: 1080, height: 1920), CGSize(width: 1920, height: 1080))] {
            let r = couvrir(s, e)
            precondition(r.insetBy(dx: -0.01, dy: -0.01).contains(CGRect(origin: .zero, size: e)))
            precondition(abs(r.width / r.height - s.width / s.height) < 0.001)
        }
        let json = #"{"tag_name":"v1.10.0","assets":[{"name":"Vitrail-Mac.dmg","browser_download_url":"https://github.com/youcefKNL/vitrail/releases/download/v1.10.0/Vitrail-Mac.dmg","digest":"sha256:ab"}]}"#
        func lu(_ j: String, _ v: String) -> String? { try! MiseAJour.lire(Data(j.utf8), v)?.1 }
        precondition(lu(json, "1.9.0") == "ab" && lu(json, "1.10.0") == nil && lu(json, "2.0.0") == nil)
        precondition(lu(json.replacingOccurrences(of: "youcefKNL", with: "autre"), "1.9.0") == nil)
        print("OK")
    }
}
