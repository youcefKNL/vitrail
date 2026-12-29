// Vitrail pour macOS 13 et plus. Un seul fichier, aucune dépendance. Accès réseau : les mises à jour, et les liens que l'utilisateur colle.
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

/// Écran verrouillé : macOS y montre le papier peint, jamais une vidéo d'appli. Vitrail y met donc une image fixe du fond,
/// et remet le papier peint d'origine quand il quitte ou quand l'option est coupée.
@MainActor final class Verrou {
    private static let dossier = URL.applicationSupportDirectory.appendingPathComponent("Vitrail", isDirectory: true)
    private var poses: [String: String] = [:]   // écran : ce que montre son papier peint
    private var taches: [String: Task<Void, Never>] = [:]
    private var origines: [String: String] {
        get { UserDefaults.standard.dictionary(forKey: "papiersPeints") as? [String: String] ?? [:] }
        set { UserDefaults.standard.set(newValue, forKey: "papiersPeints") }
    }

    /// shortcut: seulement le bureau (Space) affiché, à étendre si quelqu'un met un papier peint différent par bureau.
    func poser(_ ecran: NSScreen, _ fichier: URL, image: Bool, zone: CGRect, erreur: @escaping @MainActor (String) -> Void) {
        let cle = ecran.cle, cadre = ecran.frame, echelle = ecran.backingScaleFactor
        let voulu = "\(fichier.path)|\(cadre)|\(echelle)|\(zone)"
        guard poses[cle] != voulu else { return }
        poses[cle] = voulu
        taches[cle]?.cancel()
        taches[cle] = Task {
            do {
                let source = try await Self.extraire(fichier, image: image)
                let png = try Self.dessiner(source, cadre, echelle, zone)
                guard !Task.isCancelled, let ecran = NSScreen.screens.first(where: { $0.cle == cle }) else { return }
                let espace = NSWorkspace.shared
                if let avant = espace.desktopImageURL(for: ecran), avant.deletingLastPathComponent().path != Self.dossier.path {
                    origines[cle] = avant.path
                }
                try FileManager.default.createDirectory(at: Self.dossier, withIntermediateDirectories: true)
                // Un nom neuf à chaque fois : macOS garde en mémoire l'ancienne image d'un même fichier.
                let neuf = Self.dossier.appendingPathComponent("\(cle)-\(UUID().uuidString).png")
                try png.write(to: neuf)
                try espace.setDesktopImageURL(neuf, for: ecran, options: [:])
                menage(cle, sauf: neuf)
            } catch {
                poses[cle] = nil
                erreur("L'écran verrouillé n'a pas pu changer : \(error.localizedDescription)")
            }
        }
    }

    func rendre(_ cle: String) {
        taches.removeValue(forKey: cle)?.cancel()
        poses[cle] = nil
        guard let avant = origines[cle], let ecran = NSScreen.screens.first(where: { $0.cle == cle }) else { return }
        guard (try? NSWorkspace.shared.setDesktopImageURL(URL(fileURLWithPath: avant), for: ecran, options: [:])) != nil else { return }
        origines[cle] = nil
        menage(cle, sauf: nil)
    }

    func toutRendre() { origines.keys.forEach(rendre) }

    private func menage(_ cle: String, sauf: URL?) {
        let f = (try? FileManager.default.contentsOfDirectory(at: Self.dossier, includingPropertiesForKeys: nil)) ?? []
        for u in f where u.lastPathComponent.hasPrefix(cle) && u.lastPathComponent != sauf?.lastPathComponent { try? FileManager.default.removeItem(at: u) }
    }

    private static func extraire(_ fichier: URL, image: Bool) async throws -> CGImage {
        if image {
            guard let i = NSImage(contentsOf: fichier)?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { throw CocoaError(.fileReadCorruptFile) }
            return i
        }
        let film = AVURLAsset(url: fichier), g = AVAssetImageGenerator(asset: film)
        g.appliesPreferredTrackTransform = true
        // Au tiers de la vidéo : le début est souvent noir.
        return try await g.image(at: CMTimeMultiplyByRatio(film.load(.duration), multiplier: 1, divisor: 3)).image
    }

    /// La part du fond visible sur cet écran.
    private static func dessiner(_ i: CGImage, _ cadre: CGRect, _ k: CGFloat, _ zone: CGRect) throws -> Data {
        guard let c = CGContext(data: nil, width: Int(cadre.width * k), height: Int(cadre.height * k), bitsPerComponent: 8, bytesPerRow: 0,
                                space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue)
        else { throw CocoaError(.fileWriteUnknown) }
        c.interpolationQuality = .high
        c.scaleBy(x: k, y: k)
        c.draw(i, in: couvrir(CGSize(width: i.width, height: i.height), zone.size).offsetBy(dx: zone.minX - cadre.minX, dy: zone.minY - cadre.minY))
        guard let r = c.makeImage(), let d = NSBitmapImageRep(cgImage: r).representation(using: .png, properties: [:]) else { throw CocoaError(.fileWriteUnknown) }
        return d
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
    @Published var verrouillage = UserDefaults.standard.bool(forKey: "verrouillage") {
        didSet {
            UserDefaults.standard.set(verrouillage, forKey: "verrouillage")
            accorderVerrou()
        }
    }
    let verrou = Verrou()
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
        accorderVerrou()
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
        accorderVerrou()
    }

    private func accorderVerrou() {
        for e in ecrans {
            let c = e.cle
            if verrouillage, let chemin = choix[c], FileManager.default.fileExists(atPath: chemin) {
                let url = URL(fileURLWithPath: chemin)
                verrou.poser(e, url, image: Self.estImage(url), zone: zone(e)) { [weak self] in self?.problemes[c] = $0 }
            } else { verrou.rendre(c) }
        }
    }

    private static func estImage(_ u: URL) -> Bool { UTType(filenameExtension: u.pathExtension)?.conforms(to: .image) ?? false }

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
        affiches[g[0]] = Affichage(presents, url, image: Self.estImage(url), erreur: signaler)
    }
}

// MARK: - Réglages

struct Reglages: View {
    @ObservedObject var murs: Murs
    @ObservedObject var lien: Lien
    @State private var adresse = ""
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
            .safeAreaInset(edge: .bottom, spacing: 0) {
                VStack(alignment: .leading, spacing: 6) {
                    HStack(spacing: 8) {
                        Text("Coller un lien vidéo").fixedSize()
                        TextField("https://…", text: $adresse).textFieldStyle(.roundedBorder).onSubmit(ajouterLien)
                            .accessibilityLabel("Lien de la vidéo à ajouter")
                        Button(lien.occupe ? "Annuler" : "Ajouter") { if lien.occupe { lien.annuler() } else { ajouterLien() } }
                    }
                    Text(lien.message).font(.caption).foregroundStyle(.secondary).lineLimit(2)
                    Text("En manque d'inspiration ? Choisis un fond sur [livelywallpaper.app](https://livelywallpaper.app/live-wallpapers/4k/), puis copie le lien de sa page ici.")
                        .font(.caption).foregroundStyle(.secondary)
                }
                .padding(.horizontal, 14).padding(.vertical, 10)
            }
            .frame(width: 592, height: 290)
            .background(Color.primary.opacity(0.05), in: RoundedRectangle(cornerRadius: 16, style: .continuous))
            .dropDestination(for: URL.self) { urls, _ in murs.ajouter(urls.filter(\.isFileURL)); return true }
            .alert("Retirer ce fond de la bibliothèque ?", isPresented: Binding(get: { aRetirer != nil }, set: { if !$0 { aRetirer = nil } })) {
                Button("Retirer", role: .destructive) { murs.bibliotheque.removeAll { $0 == aRetirer }; aRetirer = nil }
                Button("Annuler", role: .cancel) { aRetirer = nil }
            } message: { Text("Le fichier reste sur ton ordinateur.") }

            VStack(spacing: 12) {
                Toggle(isOn: Binding(get: { demarrage }, set: regler)) {
                    Text("Ouvrir au démarrage").frame(maxWidth: .infinity, alignment: .leading)
                }
                Toggle(isOn: $murs.verrouillage) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Mettre aussi mon fond sur l'écran verrouillé")
                        Text("Une image fixe : macOS n'y accepte pas de vidéo. Ton papier peint revient quand tu quittes Vitrail.")
                            .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                }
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

    private func ajouterLien() {
        lien.telecharger(adresse) { murs.ajouter([$0]); adresse = "" }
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
        guard p.tag_name.dropFirst().compare(actuelle, options: .numeric) == .orderedDescending else { return nil }
        return try trouver(json, depot, "Vitrail-Mac.dmg")
    }

    /// Lien et empreinte d'un fichier de la dernière version publiée par un dépôt.
    static func trouver(_ json: Data, _ depot: String, _ nom: String) throws -> (URL, String)? {
        let p = try JSONDecoder().decode(Publication.self, from: json)
        guard let f = p.assets.first(where: { $0.name == nom }), let d = f.digest, d.hasPrefix("sha256:"),
              f.browser_download_url.absoluteString.hasPrefix("https://github.com/\(depot)/releases/download/") else { return nil }
        return (f.browser_download_url, String(d.dropFirst(7)))
    }

    static func conforme(_ fichier: URL, _ empreinte: String) throws -> Bool {
        SHA256.hash(data: try Data(contentsOf: fichier)).map { String(format: "%02x", $0) }.joined() == empreinte.lowercased()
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
        guard try conforme(dmg, empreinte) else { throw CocoaError(.fileReadCorruptFile) }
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

// MARK: - Lien vidéo

struct Echec: LocalizedError { let errorDescription: String? }

/// « Coller un lien » : télécharge la vidéo avec yt-dlp, un outil libre récupéré au premier lien sur sa page GitHub officielle.
@MainActor final class Lien: ObservableObject {
    @Published private(set) var occupe = false
    @Published private(set) var message = "YouTube et la plupart des sites. Seulement pour des vidéos que tu as le droit de télécharger."
    private var enCours: Process?
    private var annule = false
    private static let outils = URL.applicationSupportDirectory.appendingPathComponent("Vitrail/outils", isDirectory: true)
    private static let videos = URL.moviesDirectory.appendingPathComponent("Vitrail", isDirectory: true)

    /// Adresse web complète, ou nil. « youtube.com/… » sans https est accepté.
    nonisolated static func nettoyer(_ texte: String) -> String? {
        var t = texte.trimmingCharacters(in: .whitespacesAndNewlines)
        if !t.contains("://") { t = "https://" + t }
        guard let u = URL(string: t), u.scheme == "https" || u.scheme == "http", u.host?.contains(".") == true else { return nil }
        return u.absoluteString
    }

    /// Le site d'inspiration proposé dans la fenêtre : sa page ne montre qu'un aperçu, la vidéo 4K est à côté.
    nonisolated static func pleine(_ adresse: String) -> String {
        adresse.replacingOccurrences(of: #"^https?://(www\.livelywallpaper\.app/live-wallpapers|livelywallpaper\.app/live-wallpapers|cdn\.livelywallpaper\.app/wallpapers)/([\w-]+)/?(preview\.mp4)?([?#].*)?$"#,
            with: "https://cdn.livelywallpaper.app/wallpapers/$2/download.mp4", options: .regularExpression)
    }

    /// Le début du nom de fichier. L'empreinte de l'adresse distingue deux vidéos de même titre.
    nonisolated static func nom(_ adresse: String) -> String {
        let fond = adresse.hasPrefix("https://cdn.livelywallpaper.app/wallpapers/") ? URL(string: adresse)?.pathComponents.dropFirst(2).first : nil
        return (fond ?? "%(title).80B") + " [" + SHA256.hash(data: Data(adresse.utf8)).prefix(4).map { String(format: "%02x", $0) }.joined() + "]"
    }

    func telecharger(_ texte: String, fini: @escaping @MainActor (URL) -> Void) {
        guard !occupe else { return }
        guard let adresse = Self.nettoyer(texte).map(Self.pleine) else {
            message = "Ce n'est pas une adresse web. Copie le lien de la vidéo dans ton navigateur."
            return
        }
        occupe = true
        annule = false
        message = "Recherche de la vidéo…"
        Task {
            do {
                let v = try await chercher(adresse)
                fini(v)
                message = "Ajoutée à la bibliothèque : \(v.lastPathComponent)"
            } catch {
                message = annule ? "Téléchargement annulé."
                    : error is URLError ? "Pas de connexion, ou GitHub ne répond pas. Réessaie plus tard." : error.localizedDescription
            }
            occupe = false
        }
    }

    func annuler() {
        guard occupe else { return }
        annule = true
        enCours?.terminate()
    }

    private func chercher(_ adresse: String) async throws -> URL {
        let fm = FileManager.default
        for d in [Self.outils, Self.videos] { try fm.createDirectory(at: d, withIntermediateDirectories: true) }
        #if arch(arm64)
        let moteur = "qjs-darwin-arm64"
        #else
        let moteur = "qjs-darwin-x86_64"
        #endif
        let ytdlp = try await outil("yt-dlp/yt-dlp", "yt-dlp_macos"), js = try await outil("quickjs-ng/quickjs", moteur)
        if annule { throw CancellationError() }
        message = "Recherche de la vidéo…"

        let p = Process(), sortie = Pipe(), erreurs = Pipe()
        p.executableURL = ytdlp
        // H.264 d'abord : tous les Mac le lisent. Pas de piste son, un fond est muet.
        p.arguments = ["--ignore-config", "--no-playlist", "--encoding", "utf-8", "--newline", "--no-mtime", "--max-filesize", "2G",
                       "--match-filter", "!is_live", "--js-runtimes", "quickjs:" + js.path,
                       "-f", "bv*[vcodec^=avc1][ext=mp4]/b[ext=mp4]/bv*[ext=mp4]/b", "-P", Self.videos.path,
                       "-o", Self.nom(adresse) + ".%(ext)s", "--no-simulate", "--progress", "--print", "after_move:filepath", "--", adresse]
        p.standardOutput = sortie
        p.standardError = erreurs
        try p.run()
        enCours = p
        defer { enCours = nil }
        let plaintes = Task.detached { String(decoding: erreurs.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self) }
        var dernier: String?
        for try await l in sortie.fileHandleForReading.bytes.lines {
            if l.hasPrefix("[download]"), let n = l.dropFirst(10).split(separator: "%").first.flatMap({ Double($0.trimmingCharacters(in: .whitespaces)) }) {
                let m = "Téléchargement : \(Int(n)) %"
                if m != message { message = m }
            } else if !l.hasPrefix("[") && !l.isEmpty { dernier = l }
        }
        let texte = await plaintes.value
        if annule {
            for f in (try? fm.contentsOfDirectory(at: Self.videos, includingPropertiesForKeys: nil)) ?? [] where ["part", "ytdl"].contains(f.pathExtension) {
                try? fm.removeItem(at: f)
            }
            throw CancellationError()
        }
        guard let dernier, fm.fileExists(atPath: dernier) else { throw Echec(errorDescription: Self.expliquer(texte)) }
        let v = URL(fileURLWithPath: dernier)
        guard try await AVURLAsset(url: v).load(.isPlayable) else { throw Echec(errorDescription: "Cette vidéo est dans un format que macOS ne sait pas lire.") }
        return v
    }

    nonisolated static func expliquer(_ erreurs: String) -> String {
        guard let e = erreurs.split(separator: "\n").last(where: { $0.hasPrefix("ERROR:") }) else { return "Vidéo en direct ou de plus de 2 Go : Vitrail ne la télécharge pas." }
        if e.contains("Unsupported URL") || e.contains("HTTP Error 404") { return "Aucune vidéo trouvée à cette adresse." }
        if e.range(of: "sign in|log ?in|private|cookies|members", options: [.regularExpression, .caseInsensitive]) != nil {
            return "Ce site demande un compte pour cette vidéo : Vitrail ne peut pas la récupérer."
        }
        return "Téléchargement impossible : " + e.dropFirst(6).trimmingCharacters(in: .whitespaces).prefix(160)
    }

    /// Les sites changent souvent : l'outil est comparé à la dernière version tous les trois jours.
    private func outil(_ depot: String, _ nom: String) async throws -> URL {
        let fm = FileManager.default, f = Self.outils.appendingPathComponent(nom)
        let la = fm.fileExists(atPath: f.path)
        if la, let d = try? fm.attributesOfItem(atPath: f.path)[.modificationDate] as? Date, d.timeIntervalSinceNow > -3 * 86400 { return f }
        do {
            let reseau = URLSession(configuration: .ephemeral)
            let (json, _) = try await reseau.data(from: URL(string: "https://api.github.com/repos/\(depot)/releases/latest")!)
            guard let (lien, empreinte) = try MiseAJour.trouver(json, depot, nom) else { throw Echec(errorDescription: "L'outil de téléchargement est introuvable sur GitHub. Réessaie plus tard.") }
            if try !la || !MiseAJour.conforme(f, empreinte) {
                message = "Préparation de l'outil de téléchargement…"
                let (recu, _) = try await reseau.download(from: lien)
                guard try MiseAJour.conforme(recu, empreinte) else { throw Echec(errorDescription: "L'outil de téléchargement est arrivé abîmé. Réessaie.") }
                try? fm.removeItem(at: f)
                try fm.moveItem(at: recu, to: f)
            }
            try fm.setAttributes([.posixPermissions: 0o755, .modificationDate: Date()], ofItemAtPath: f.path)
        } catch { if !fm.fileExists(atPath: f.path) { throw error is DecodingError ? Echec(errorDescription: "GitHub est occupé. Réessaie dans une heure.") : error } }   // l'outil déjà là suffit souvent
        return f
    }
}

// MARK: - Application

@main @MainActor final class Vitrail: NSObject, NSApplicationDelegate {
    private let murs = Murs()
    private let lien = Lien()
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
                        while fenetre?.isVisible == true || lien.occupe { try? await Task.sleep(nanoseconds: 60_000_000_000) }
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

    func applicationWillTerminate(_ n: Notification) { lien.annuler(); murs.verrou.toutRendre() }

    func applicationShouldHandleReopen(_ s: NSApplication, hasVisibleWindows v: Bool) -> Bool { ouvrir(); return false }

    @objc private func ouvrir() {
        if fenetre == nil {
            let vue = NSHostingController(rootView: Reglages(murs: murs, lien: lien))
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
        precondition(Lien.nettoyer(" youtube.com/watch?v=a ") == "https://youtube.com/watch?v=a")
        precondition(Lien.pleine("https://livelywallpaper.app/live-wallpapers/a-b/") == "https://cdn.livelywallpaper.app/wallpapers/a-b/download.mp4")
        precondition(Lien.nom("https://cdn.livelywallpaper.app/wallpapers/a-b/download.mp4").hasPrefix("a-b ["))
        for c in ["file:///x.mp4", "bonjour", "", "--exec calc"] { precondition(Lien.nettoyer(c) == nil) }
        print("OK")
    }
}
