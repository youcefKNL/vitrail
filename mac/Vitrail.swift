// Vitrail pour macOS 13 et plus. Un seul fichier, aucune dépendance, aucun accès réseau.
import AVFoundation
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
    private var lecteur: AVQueuePlayer?
    private var boucle: AVPlayerLooper?
    private var suivis: [NSObjectProtocol] = []
    private var etat: NSKeyValueObservation?

    init(_ ecran: NSScreen, _ fichier: URL, image: Bool, erreur: @escaping @MainActor (String) -> Void) {
        super.init(contentRect: ecran.frame, styleMask: .borderless, backing: .buffered, defer: false)
        setFrame(ecran.frame, display: false)
        level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopWindow)) + 1)
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        ignoresMouseEvents = true
        isReleasedWhenClosed = false
        backgroundColor = .black
        let vue = NSView(frame: NSRect(origin: .zero, size: ecran.frame.size))
        vue.wantsLayer = true
        contentView = vue

        if image {
            guard let i = NSImage(contentsOf: fichier), i.size.width > 0 else {
                erreur("Cette image est illisible. Essaie un JPG ou un PNG.")
                return
            }
            let v = NSImageView(frame: couvrir(i.size, vue.bounds.size))
            v.imageScaling = .scaleAxesIndependently
            v.animates = true
            v.image = i
            vue.addSubview(v)
        } else {
            let element = AVPlayerItem(url: fichier)
            let l = AVQueuePlayer()
            l.isMuted = true
            l.preventsDisplaySleepDuringVideoPlayback = false
            boucle = AVPlayerLooper(player: l, templateItem: element)
            let calque = AVPlayerLayer(player: l)
            calque.videoGravity = .resizeAspectFill
            calque.frame = vue.bounds
            vue.layer?.addSublayer(calque)
            lecteur = l
            etat = boucle?.observe(\.status) { b, _ in
                guard b.status == .failed else { return }
                Task { @MainActor in erreur("macOS ne sait pas lire cette vidéo. Essaie un fichier MP4 ou MOV.") }
            }
            // Écran entièrement couvert = rien à voir, donc rien à décoder.
            suivis.append(NotificationCenter.default.addObserver(
                forName: NSWindow.didChangeOcclusionStateNotification, object: self, queue: .main) { [weak self] _ in
                    MainActor.assumeIsolated { self?.accorder() }
                })
        }
        orderFront(nil)
        accorder()
    }

    private func accorder() {
        if occlusionState.contains(.visible) { lecteur?.play() } else { lecteur?.pause() }
    }

    func fermer() {
        suivis.forEach(NotificationCenter.default.removeObserver)
        etat = nil
        lecteur?.pause()
        boucle?.disableLooping()
        close()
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
    private var affiches: [String: Mur] = [:]

    func choisir(_ cle: String, _ fichier: URL?) {
        choix[cle] = fichier?.path
        UserDefaults.standard.set(choix, forKey: "fonds")
        if let fichier { ajouter([fichier]) }
        afficher(cle)
    }

    func ajouter(_ fichiers: [URL]) {
        let neufs = fichiers.map(\.path).filter { !bibliotheque.contains($0) }
        if !neufs.isEmpty { bibliotheque.insert(contentsOf: neufs, at: 0) }
    }

    func toutAfficher() {
        ecrans = NSScreen.screens
        Set(affiches.keys).union(choix.keys).forEach(afficher)
    }

    private func afficher(_ cle: String) {
        affiches.removeValue(forKey: cle)?.fermer()
        problemes[cle] = nil
        guard let ecran = ecrans.first(where: { $0.cle == cle }), let chemin = choix[cle] else { return }
        guard FileManager.default.fileExists(atPath: chemin) else {
            problemes[cle] = "Fichier introuvable. Choisis-le à nouveau."
            return
        }
        let url = URL(fileURLWithPath: chemin)
        let image = UTType(filenameExtension: url.pathExtension)?.conforms(to: .image) ?? false
        affiches[cle] = Mur(ecran, url, image: image) { [weak self] in self?.problemes[cle] = $0 }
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
            maquette
                .frame(width: 560, height: 200)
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
        return murs.choix[c].map { ($0 as NSString).lastPathComponent } ?? "Choisis un fond ci-dessous, ou dépose un fichier sur l'écran."
    }

    /// Les écrans, disposés comme sur le bureau.
    private var maquette: some View {
        GeometryReader { g in
            let tout = murs.ecrans.map(\.frame).reduce(CGRect.null) { $0.union($1) }
            let k = min(g.size.width / max(tout.width, 1), g.size.height / max(tout.height, 1))
            ForEach(murs.ecrans, id: \.cle) { e in
                Tuile(nom: e.localizedName, fichier: murs.choix[e.cle], actif: e.cle == ecran?.cle) { choisi = e.cle } deposer: {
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
    let nom: String, fichier: String?, actif: Bool
    let choisir: () -> Void
    let deposer: (URL) -> Void
    @State private var vignette: NSImage?

    var body: some View {
        Button(action: choisir) {
            Color(white: 0.23)
                .overlay { if let v = vignette { Image(nsImage: v).resizable().scaledToFill() } }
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
        if !alOuverture { ouvrir() }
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
        print("OK")
    }
}
