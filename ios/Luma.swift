import UIKit
import CoreBluetooth

@main
final class App: UIResponder, UIApplicationDelegate {
    var window: UIWindow?
    func application(_ application: UIApplication, didFinishLaunchingWithOptions options: [UIApplication.LaunchOptionsKey:Any]? = nil) -> Bool {
        window = UIWindow(frame: UIScreen.main.bounds)
        window?.rootViewController = Remote()
        window?.makeKeyAndVisible()
        return true
    }
}

final class Remote: UIViewController, CBCentralManagerDelegate, CBPeripheralDelegate {
    var manager: CBCentralManager!
    var strip: CBPeripheral?
    var channel: CBCharacteristic?
    var found = [UUID:CBPeripheral]()
    var queue = [[UInt8]]()
    var pending: [UInt8]?
    var busy = false
    var animation = 0
    var start = Date()
    var timer: Timer?
    let status = UILabel(), search = UIButton(type: .system)
    let swatch = UIView(), hue = UISlider(), level = UISlider(), speed = UISlider()
    let effects = UISegmentedControl(items: ["Цвет","2021","Радуга","Дыхание"])
    let accent = UIColor(red: 0.76,green: 0.6,blue: 1,alpha: 1)
    let profiles = ["FFF0":"FFF3","FFE5":"FFE9"]
    var base: [UInt8] = [151,47,255]

    func button(_ title: String, _ action: Selector, _ existing: UIButton? = nil) -> UIButton {
        let b = existing ?? UIButton(type: .system)
        b.backgroundColor = UIColor(white: 0.16,alpha: 1)
        b.layer.cornerRadius = 14
        b.setTitle(title,for: .normal)
        b.setTitleColor(accent,for: .normal)
        b.titleLabel?.font = .boldSystemFont(ofSize: 16)
        b.heightAnchor.constraint(equalToConstant: 49).isActive = true
        b.addTarget(self,action: action,for: .touchUpInside)
        return b
    }
    func label(_ text: String) -> UILabel {
        let l = UILabel()
        l.text = text
        l.font = .systemFont(ofSize: 15,weight: .semibold)
        l.textColor = .lightGray
        return l
    }
    override func viewDidLoad() {
        super.viewDidLoad()
        overrideUserInterfaceStyle = .dark
        view.backgroundColor = UIColor(white: 0.065,alpha: 1)
        let scroll = UIScrollView()
        scroll.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(scroll)
        let root = UIStackView()
        root.axis = .vertical
        root.spacing = 16
        root.translatesAutoresizingMaskIntoConstraints = false
        scroll.addSubview(root)
        let safe = view.safeAreaLayoutGuide
        NSLayoutConstraint.activate([
            scroll.topAnchor.constraint(equalTo: safe.topAnchor), scroll.bottomAnchor.constraint(equalTo: safe.bottomAnchor),
            scroll.leadingAnchor.constraint(equalTo: safe.leadingAnchor), scroll.trailingAnchor.constraint(equalTo: safe.trailingAnchor),
            root.widthAnchor.constraint(equalTo: scroll.frameLayoutGuide.widthAnchor,constant: -44),
            root.topAnchor.constraint(equalTo: scroll.contentLayoutGuide.topAnchor,constant: 24),
            root.bottomAnchor.constraint(equalTo: scroll.contentLayoutGuide.bottomAnchor,constant: -24),
            root.leadingAnchor.constraint(equalTo: scroll.contentLayoutGuide.leadingAnchor,constant: 22),
            root.trailingAnchor.constraint(equalTo: scroll.contentLayoutGuide.trailingAnchor,constant: -22)])
        let title = label("///  LUMA   /   MOBILE")
        title.font = .boldSystemFont(ofSize: 24)
        title.textColor = accent
        status.numberOfLines = 0
        status.text = "ELK-BLEDOM"
        swatch.heightAnchor.constraint(equalToConstant: 104).isActive = true
        swatch.layer.cornerRadius = 22
        let row = UIStackView(arrangedSubviews:[button("Вкл",#selector(on)),button("Выкл",#selector(off))])
        row.distribution = .fillEqually
        row.spacing = 10
        hue.value = 0.745
        level.value = 0.6
        speed.minimumValue = 4
        speed.maximumValue = 60
        speed.value = 12
        effects.selectedSegmentIndex = 0
        effects.addTarget(self,action:#selector(effect),for:.valueChanged)
        for slider in [hue,level,speed] { slider.minimumTrackTintColor = accent }
        hue.addTarget(self,action:#selector(tint),for:.valueChanged)
        level.addTarget(self,action:#selector(brightness),for:.valueChanged)
        let views: [UIView] = [title,status,button("Найти ленту",#selector(scan),search),row,swatch,label("Оттенок"),hue,label("Яркость"),level,effects,label("Длина цикла   ·   4–60 с"),speed]
        for v in views {root.addArrangedSubview(v)}
        color(base)
        manager = CBCentralManager(delegate: self,queue: .main)
        timer = Timer.scheduledTimer(withTimeInterval: 0.1,repeats: true) { [weak self] _ in self?.tick() }
    }
    func centralManagerDidUpdateState(_ central: CBCentralManager) {
        if central.state != .poweredOn { reset("Включи Bluetooth и разреши доступ к нему.") }
        else {status.text = "Готов к поиску ELK-BLEDOM"}
    }
    func reset(_ message: String) {
        channel = nil
        strip = nil
        busy = false
        pending = nil
        queue.removeAll()
        animation = 0
        effects.selectedSegmentIndex = 0
        status.text = message
        search.setTitle("Найти ленту",for:.normal)
    }
    @objc func scan() {
        guard manager.state == .poweredOn else {status.text = "Bluetooth недоступен"; return}
        if let device = strip {manager.cancelPeripheralConnection(device);reset("Отключено");return}
        if manager.isScanning {return}
        status.text = "Поиск…"
        found.removeAll()
        manager.scanForPeripherals(withServices:nil)
        DispatchQueue.main.asyncAfter(deadline:.now()+5) { [weak self] in
            guard let self = self, self.manager.isScanning else {return}
            self.manager.stopScan()
            if self.found.isEmpty {self.status.text = "Не найдено. Отключи ленту от ПК."; return}
            let picker = UIAlertController(title:"Выбери ленту",message:nil,preferredStyle:.alert)
            for (id,device) in self.found {
                picker.addAction(UIAlertAction(title:"ELK-BLEDOM · "+String(id.uuidString.suffix(4)),style:.default) { _ in
                    self.strip = device
                    self.status.text = "Подключение…"
                    self.search.setTitle("Отключиться",for:.normal)
                    self.manager.connect(device)
                })
            }
            picker.addAction(UIAlertAction(title:"Отмена",style:.cancel){ _ in self.status.text = "Отключено" })
            self.present(picker,animated:true)
        }
    }
    func centralManager(_ central:CBCentralManager,didDiscover peripheral:CBPeripheral,advertisementData:[String:Any],rssi RSSI:NSNumber) {
        let name = (advertisementData[CBAdvertisementDataLocalNameKey] as? String) ?? peripheral.name ?? ""
        if name.uppercased().contains("BLEDOM") {found[peripheral.identifier] = peripheral}
    }
    func centralManager(_ central:CBCentralManager,didConnect peripheral:CBPeripheral) {
        guard peripheral === strip else {return}
        peripheral.delegate = self
        peripheral.discoverServices(profiles.keys.map {CBUUID(string:$0)})
    }
    func centralManager(_ central:CBCentralManager,didFailToConnect peripheral:CBPeripheral,error:Error?) {
        if peripheral === strip {reset("Не удалось подключиться")}
    }
    func centralManager(_ central:CBCentralManager,didDisconnectPeripheral peripheral:CBPeripheral,error:Error?) {
        if peripheral === strip {reset("Отключено")}
    }
    func peripheral(_ p:CBPeripheral,didDiscoverServices error:Error?) {
        guard p === strip else {return}
        guard let services = p.services,!services.isEmpty else {status.text = "Сервис BLEDOM не найден";return}
        for s in services {if let id = profiles[s.uuid.uuidString] {p.discoverCharacteristics([CBUUID(string:id)],for:s)}}
    }
    func peripheral(_ p:CBPeripheral,didDiscoverCharacteristicsFor s:CBService,error:Error?) {
        guard p === strip, channel == nil else {return}
        for c in s.characteristics ?? [] where c.uuid.uuidString == profiles[s.uuid.uuidString] {
            if c.properties.contains(.writeWithoutResponse) || c.properties.contains(.write) {
                channel = c
                animation = 0
                effects.selectedSegmentIndex = 0
                pending = nil
                status.text = "ELK-BLEDOM · подключено"
                return
            }
        }
        status.text = "Нет канала управления"
    }
    func peripheral(_ p:CBPeripheral,didWriteValueFor c:CBCharacteristic,error:Error?) {
        guard p === strip else {return}
        busy = false
        if error != nil {status.text = "Ошибка отправки"}
    }
    @objc func on() {
        guard channel != nil else {return}
        queue = [[126,4,4,240,0,1,255,0,239]]
        brightness()
        color(base)
    }
    @objc func off() {
        animation = 0
        effects.selectedSegmentIndex = 0
        pending = nil
        if channel != nil {queue = [[126,4,4,0,0,0,255,0,239]]}
    }
    @objc func brightness() {
        guard channel != nil else {return}
        queue.removeAll { $0[2] == 1 }
        queue.append([126,4,1,UInt8(max(1,level.value*100)),255,255,255,0,239])
    }
    func rgb(_ h:Double) -> [UInt8] {
        let c = UIColor(hue:CGFloat(h),saturation:1,brightness:1,alpha:1)
        var r:CGFloat = 0,g:CGFloat = 0,b:CGFloat = 0,a:CGFloat = 0
        c.getRed(&r,green:&g,blue:&b,alpha:&a)
        return [r,g,b].map {UInt8(clamping:Int($0*255))}
    }
    @objc func tint() {base = rgb(Double(hue.value)); effects.selectedSegmentIndex = 0;effect()}
    @objc func effect() {
        animation = effects.selectedSegmentIndex
        start = Date()
        if animation == 0 {color(base)}
    }
    func color(_ c:[UInt8]) {
        swatch.backgroundColor = UIColor(red:CGFloat(c[0])/255,green:CGFloat(c[1])/255,blue:CGFloat(c[2])/255,alpha:1)
        if channel != nil {pending = [126,7,5,3]+c+[16,239]}
    }
    func tick() {
        let t = (Date().timeIntervalSince(start)/Double(speed.value)).truncatingRemainder(dividingBy:1)
        if animation == 1 {
            let seq:[[Double]] = [[71,0,255],[253,16,158],[119,18,255],[0,207,255],[113,20,255],[255,32,118]]
            let x = max(0,t)*6
            let i = Int(x)%6
            let k = (1-cos(Double.pi*(x-floor(x))))/2
            var c = [UInt8]()
            for j in 0..<3 {
                let value = seq[i][j]*(1-k)+seq[(i+1)%6][j]*k
                c.append(UInt8(clamping:Int(value.rounded())))
            }
            color(c)
        } else if animation == 2 {color(rgb(t))}
        else if animation == 3 {color(base.map {UInt8(Double($0)*(0.58-0.41*cos(2*Double.pi*t)))})}
        guard let p = strip,let c = channel,!busy else {return}
        let fast = c.properties.contains(.writeWithoutResponse)
        if fast && !p.canSendWriteWithoutResponse {return}
        let data:[UInt8]
        if !queue.isEmpty {data = queue.removeFirst()}
        else if let frame = pending {data = frame;pending = nil}
        else {return}
        busy = !fast
        p.writeValue(Data(data),for:c,type:fast ? .withoutResponse:.withResponse)
    }
}