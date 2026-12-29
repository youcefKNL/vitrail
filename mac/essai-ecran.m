// Pour les essais seulement : branche un second écran simulé tant que ce programme tourne (interface privée d'Apple).
#import <Cocoa/Cocoa.h>
@interface Descriptif : NSObject
@property(retain) dispatch_queue_t queue; @property(retain) NSString *name;
@property unsigned maxPixelsWide, maxPixelsHigh, productID, vendorID, serialNum; @property CGSize sizeInMillimeters;
@end
@interface Reglage : NSObject
@property(retain) NSArray *modes; @property unsigned hiDPI;
@end
@interface Fabrique : NSObject
- (id)initWithWidth:(unsigned)l height:(unsigned)h refreshRate:(double)f;
- (id)initWithDescriptor:(id)d;
- (BOOL)applySettings:(id)r;
@end
int main(void) {
    Descriptif *d = [NSClassFromString(@"CGVirtualDisplayDescriptor") new];
    d.queue = dispatch_get_main_queue(); d.name = @"Essai";
    d.maxPixelsWide = 1280; d.maxPixelsHigh = 1024; d.sizeInMillimeters = CGSizeMake(340, 270);
    d.productID = 1; d.vendorID = 1; d.serialNum = 1;
    id ecran = [(Fabrique *)[NSClassFromString(@"CGVirtualDisplay") alloc] initWithDescriptor:d];
    Reglage *r = [NSClassFromString(@"CGVirtualDisplaySettings") new];
    r.modes = @[[(Fabrique *)[NSClassFromString(@"CGVirtualDisplayMode") alloc] initWithWidth:1280 height:1024 refreshRate:60]];
    printf("écran simulé : %d\n", [ecran applySettings:r]); fflush(stdout);
    dispatch_main();
}
