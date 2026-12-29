// Fabrique une courte vidéo de test : un fond bleu où passe une barre orange, plus une diagonale fixe.
import AVFoundation
let url = URL(fileURLWithPath: CommandLine.arguments[1])
try? FileManager.default.removeItem(at: url)
let w = try AVAssetWriter(outputURL: url, fileType: .mov)
let e = AVAssetWriterInput(mediaType: .video, outputSettings: [
    AVVideoCodecKey: AVVideoCodecType.h264, AVVideoWidthKey: 640, AVVideoHeightKey: 360])
let a = AVAssetWriterInputPixelBufferAdaptor(assetWriterInput: e, sourcePixelBufferAttributes: [
    kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32ARGB,
    kCVPixelBufferWidthKey as String: 640, kCVPixelBufferHeightKey as String: 360])
w.add(e); w.startWriting(); w.startSession(atSourceTime: .zero)
for i in 0..<90 {
    while !e.isReadyForMoreMediaData { usleep(1000) }
    var b: CVPixelBuffer?
    CVPixelBufferPoolCreatePixelBuffer(nil, a.pixelBufferPool!, &b)
    CVPixelBufferLockBaseAddress(b!, [])
    let c = CGContext(data: CVPixelBufferGetBaseAddress(b!), width: 640, height: 360, bitsPerComponent: 8,
        bytesPerRow: CVPixelBufferGetBytesPerRow(b!), space: CGColorSpaceCreateDeviceRGB(),
        bitmapInfo: CGImageAlphaInfo.noneSkipFirst.rawValue)!
    c.setFillColor(CGColor(red: 0, green: 0.3, blue: 0.8, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: 640, height: 360))
    c.setFillColor(CGColor(red: 1, green: 0.6, blue: 0, alpha: 1)); c.fill(CGRect(x: i * 7, y: 0, width: 60, height: 360))
    c.setStrokeColor(CGColor(red: 1, green: 1, blue: 1, alpha: 1)); c.setLineWidth(4)
    c.move(to: .zero); c.addLine(to: CGPoint(x: 640, y: 360)); c.strokePath()
    CVPixelBufferUnlockBaseAddress(b!, [])
    a.append(b!, withPresentationTime: CMTime(value: CMTimeValue(i), timescale: 30))
}
e.markAsFinished()
let fin = DispatchSemaphore(value: 0)
w.finishWriting { fin.signal() }
fin.wait()
precondition(w.status == .completed)
