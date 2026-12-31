#import "Specimens.h"
#import <objc/runtime.h>

@interface Made : NSObject
@property NSString *page, *name; @property CGFloat width; @property BOOL beside; @property (copy) UIView *(^make)(void); @property UIView *view;
@end
@implementation Made @end

static NSMutableArray<Made *> *s_made;
static NSMutableDictionary<NSString *, void (^)(UIView *, void (^)(void))> *s_motions;
static NSMutableDictionary<NSString *, void (^)(UIView *)> *s_opens;
static NSMutableString *s_said;

NSString *Arg(NSString *n, NSString *d) { return [NSUserDefaults.standardUserDefaults stringForKey:n] ?: d; }
double Num(NSString *n, double d) { NSString *v = Arg(n, nil); return v ? v.doubleValue : d; }

static void Add(NSString *page, NSString *name, CGFloat width, BOOL beside, UIView *(^make)(void)) {
  if (!s_made) s_made = [NSMutableArray new];
  Made *m = [Made new]; m.page = page; m.name = name; m.width = width; m.beside = beside; m.make = make; [s_made addObject:m];
}
void Specimen(NSString *page, NSString *name, CGFloat width, UIView *(^make)(void)) { Add(page, name, width, NO, make); }
void Beside(NSString *page, NSString *name, CGFloat width, UIView *(^make)(void)) { Add(page, name, width, YES, make); }
void Motion(NSString *name, void (^run)(UIView *, void (^)(void))) { if (!s_motions) s_motions = [NSMutableDictionary new]; s_motions[name] = run; }
void Opens(NSString *page, void (^run)(UIView *)) { if (!s_opens) s_opens = [NSMutableDictionary new]; s_opens[page] = run; }
void Say(NSString *format, ...) { va_list a; va_start(a, format); [s_said appendFormat:@"%@\n", [[NSString alloc] initWithFormat:format arguments:a]]; va_end(a); }

NSString *Hex(UIColor *color, UITraitCollection *traits) {
  if (!color) return nil;
  CGColorRef c = [color resolvedColorWithTraitCollection:traits].CGColor;
  CGColorSpaceRef srgb = CGColorSpaceCreateWithName(kCGColorSpaceExtendedSRGB);
  CGColorRef s = CGColorCreateCopyByMatchingToColorSpace(srgb, kCGRenderingIntentRelativeColorimetric, c, NULL); CGColorSpaceRelease(srgb);
  if (!s) return @"pattern";
  const CGFloat *v = CGColorGetComponents(s);
  NSString *h = [NSString stringWithFormat:@"%02X%02X%02X@%.4g", (int)lround(MAX(0, MIN(1, v[0])) * 255), (int)lround(MAX(0, MIN(1, v[1])) * 255), (int)lround(MAX(0, MIN(1, v[2])) * 255), v[3]];
  CGColorRelease(s); return h;
}

@interface Follower : NSObject @property NSString *name; @property CALayer *layer; @property CADisplayLink *link; @property double start, end; @property NSString *last; @end
@implementation Follower
- (void)tick {
  CALayer *p = self.layer.presentationLayer ?: self.layer; CALayer *root = self.layer; while (root.superlayer) root = root.superlayer;
  CGRect f = [(root.presentationLayer ?: root) convertRect:p.bounds fromLayer:p]; double now = CACurrentMediaTime();
  NSString *line = [NSString stringWithFormat:@"x %.2f y %.2f w %.2f h %.2f opacity %.3f radius %.2f fill %@", f.origin.x, f.origin.y, f.size.width, f.size.height, p.opacity, p.cornerRadius, p.backgroundColor ? Hex([UIColor colorWithCGColor:p.backgroundColor], UITraitCollection.currentTraitCollection) : @"-"];
  if (![line isEqual:self.last]) { Say(@"%@ %6.1f ms %@", self.name, (now - self.start) * 1000, line); self.last = line; }
  if (now > self.end) [self.link invalidate];
}
@end
void Follow(NSString *name, CALayer *layer, double seconds) {
  Follower *f = [Follower new]; f.name = name; f.layer = layer; f.start = CACurrentMediaTime(); f.end = f.start + seconds;
  f.link = [CADisplayLink displayLinkWithTarget:f selector:@selector(tick)]; [f.link addToRunLoop:NSRunLoop.mainRunLoop forMode:NSRunLoopCommonModes];
}

/// A view and all in it: where it is in its specimen, and what a skin has to draw.
static void Describe(UIView *v, UIView *within, int depth) {
  CGRect f = [v convertRect:v.bounds toView:within]; CALayer *l = v.layer; NSMutableString *s = [NSMutableString new];
  [s appendFormat:@"%*s%@ [%.2f %.2f %.2f %.2f]", depth * 2, "", NSStringFromClass(v.class), f.origin.x, f.origin.y, f.size.width, f.size.height];
  if (v.hidden) [s appendString:@" hidden"];
  if (v.alpha != 1) [s appendFormat:@" alpha %.3g", v.alpha];
  if (l.cornerRadius) [s appendFormat:@" radius %.3g%@", l.cornerRadius, [l.cornerCurve isEqual:kCACornerCurveContinuous] ? @" continuous" : @""];
  if (v.backgroundColor && CGColorGetAlpha([v.backgroundColor resolvedColorWithTraitCollection:v.traitCollection].CGColor) > 0) [s appendFormat:@" fill %@", Hex(v.backgroundColor, v.traitCollection)];
  if (l.borderWidth) [s appendFormat:@" border %.3g %@", l.borderWidth, Hex([UIColor colorWithCGColor:l.borderColor], v.traitCollection)];
  if (l.shadowOpacity) [s appendFormat:@" shadow %.3g r %.3g (%.3g %.3g)", l.shadowOpacity, l.shadowRadius, l.shadowOffset.width, l.shadowOffset.height];
  if (!CGAffineTransformIsIdentity(v.transform)) [s appendFormat:@" transform %@", NSStringFromCGAffineTransform(v.transform)];
  if ([v isKindOfClass:UILabel.class]) { UILabel *t = (id)v; [s appendFormat:@" \"%@\" %@ %.4g pt weight %@ line %.4g color %@", t.text, t.font.fontName, t.font.pointSize, [[t.font.fontDescriptor objectForKey:UIFontDescriptorTraitsAttribute] valueForKey:UIFontWeightTrait], t.font.lineHeight, Hex(t.textColor, t.traitCollection)]; }
  if ([v isKindOfClass:UITextField.class]) { UITextField *t = (id)v; [s appendFormat:@" text %@ %.4g pt color %@", t.font.fontName, t.font.pointSize, Hex(t.textColor, t.traitCollection)]; }
  if ([v isKindOfClass:UITextView.class]) { UITextView *t = (id)v; [s appendFormat:@" text %@ %.4g pt inset %@ padding %.3g", t.font.fontName, t.font.pointSize, NSStringFromUIEdgeInsets(t.textContainerInset), t.textContainer.lineFragmentPadding]; }
  if ([v isKindOfClass:UIImageView.class]) { UIImageView *t = (id)v; if (t.image) [s appendFormat:@" image %.4g x %.4g tint %@ %@", t.image.size.width, t.image.size.height, Hex(t.tintColor, t.traitCollection), t.image.isSymbolImage ? [t.image.description componentsSeparatedByString:@"symbol("].lastObject : @""]; }
  if ([v isKindOfClass:UIVisualEffectView.class]) { UIVisualEffectView *t = (id)v; [s appendFormat:@" effect %@", t.effect]; }
  Say(@"%@", s);
  for (CALayer *c in l.sublayers) {
    BOOL ofView = [c.delegate isKindOfClass:UIView.class]; if (ofView) continue;
    CGRect cf = [within.layer convertRect:c.bounds fromLayer:c];
    Say(@"%*s- %@ [%.2f %.2f %.2f %.2f] radius %.3g fill %@ opacity %.3g%@", depth * 2 + 2, "", c.class, cf.origin.x, cf.origin.y, cf.size.width, cf.size.height, c.cornerRadius, c.backgroundColor ? Hex([UIColor colorWithCGColor:c.backgroundColor], v.traitCollection) : @"-", c.opacity, c.hidden ? @" hidden" : @"");
  }
  for (UIView *c in v.subviews) Describe(c, within, depth + 1);
}

@interface Page : UIViewController @end
@implementation Page
- (void)viewDidLoad {
  [super viewDidLoad]; self.view.backgroundColor = [Arg(@"on", @"plain") isEqual:@"grouped"] ? UIColor.systemGroupedBackgroundColor : UIColor.systemBackgroundColor;
  if ([Arg(@"on", @"") isEqual:@"picture"]) [self picture];
}
/// The picture the glass is compared over: the same stripes and bands as the Playground draws.
- (void)picture {
  uint32_t c[] = {0xFDE68A, 0xFB7185, 0x0EA5E9, 0x16A34A, 0xFFFFFF, 0x111827};
  CGSize s = self.view.bounds.size;
  for (int i = 0; i * 24 < s.height; i++) { UIView *v = [[UIView alloc] initWithFrame:CGRectMake(0, i * 24, s.width, 24)]; uint32_t k = c[i % 6]; v.backgroundColor = [UIColor colorWithRed:(k >> 16 & 255) / 255. green:(k >> 8 & 255) / 255. blue:(k & 255) / 255. alpha:1]; [self.view addSubview:v]; }
}
- (void)viewDidAppear:(BOOL)a {
  [super viewDidAppear:a]; NSString *page = Arg(@"page", @"buttons"); s_said = [NSMutableString new];
  double left = Num(@"left", 20), x = left, y = Num(@"top", 70), row = 0; UIView *root = self.view; NSString *only = Arg(@"only", nil);
  for (Made *m in s_made) {
    if (![m.page isEqual:page] || (only && ![m.name isEqual:only])) continue;
    UIView *v = m.make(); m.view = v; [root addSubview:v]; CGSize s = v.bounds.size;
    CGSize fit = [v systemLayoutSizeFittingSize:CGSizeMake(m.width ?: UILayoutFittingCompressedSize.width, UILayoutFittingCompressedSize.height) withHorizontalFittingPriority:m.width ? UILayoutPriorityRequired : UILayoutPriorityFittingSizeLevel verticalFittingPriority:UILayoutPriorityFittingSizeLevel];
    if (v.tag == 1) fit = s; if (m.width) fit.width = m.width;
    if (m.beside) x += 0; else { x = left; y += row; row = 0; }
    v.translatesAutoresizingMaskIntoConstraints = YES; v.frame = CGRectMake(x, y, fit.width, fit.height); x = ceil(x + fit.width) + 16; row = MAX(row, ceil(fit.height) + 14);
  }
  [root layoutIfNeeded];
  dispatch_after(dispatch_time(DISPATCH_TIME_NOW, Num(@"wait", 0.4) * NSEC_PER_SEC), dispatch_get_main_queue(), ^{
    void (^end)(void) = ^{
      [s_said writeToFile:[NSHomeDirectory() stringByAppendingPathComponent:@"Documents/said.txt"] atomically:YES encoding:NSUTF8StringEncoding error:nil];
      [@"" writeToFile:[NSHomeDirectory() stringByAppendingPathComponent:@"Documents/done"] atomically:YES encoding:NSUTF8StringEncoding error:nil];
    };
    NSString *motion = Arg(@"motion", nil);
    if (motion) { if (!s_motions[motion]) { Say(@"no motion %@: %@", motion, s_motions.allKeys); end(); } else s_motions[motion](root, end); return; }
    if (s_opens[page]) {
      s_opens[page](root);
      dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1.6 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{
        Say(@"= %@ 0 0 %.3f %.3f 0", page, root.bounds.size.width, root.bounds.size.height);
        for (UIWindow *w in root.window.windowScene.windows) { if (w.hidden) continue; Say(@"- window %@", w.class); for (UIView *v in w.subviews) if (![root isDescendantOfView:v]) Describe(v, w, 1); }
        end();
      });
      return;
    }
    for (Made *m in s_made) if (m.view) { CGRect f = m.view.frame; Say(@"= %@ %.3f %.3f %.3f %.3f %.3f", m.name, f.origin.x, f.origin.y, f.size.width, f.size.height, m.width); Describe(m.view, m.view, 1); }
    end();
  });
}
- (UIInterfaceOrientationMask)supportedInterfaceOrientations { return Num(@"landscape", 0) ? UIInterfaceOrientationMaskLandscapeRight : UIInterfaceOrientationMaskAll; }
- (BOOL)prefersStatusBarHidden { return YES; }
- (BOOL)prefersHomeIndicatorAutoHidden { return YES; }
@end

@interface App : UIResponder <UIApplicationDelegate, UIWindowSceneDelegate> @property (nonatomic, strong) UIWindow *window; @end
@implementation App
- (UISceneConfiguration *)application:(UIApplication *)a configurationForConnectingSceneSession:(UISceneSession *)s options:(UISceneConnectionOptions *)o { UISceneConfiguration *c = [[UISceneConfiguration alloc] initWithName:nil sessionRole:s.role]; c.delegateClass = App.class; return c; }
- (void)scene:(UIScene *)s willConnectToSession:(UISceneSession *)ss options:(UISceneConnectionOptions *)o {
  UIWindow *w = self.window = [[UIWindow alloc] initWithWindowScene:(UIWindowScene *)s];
  NSDictionary *sizes = @{@"XS": UIContentSizeCategoryExtraSmall, @"S": UIContentSizeCategorySmall, @"M": UIContentSizeCategoryMedium, @"L": UIContentSizeCategoryLarge, @"XL": UIContentSizeCategoryExtraLarge, @"XXL": UIContentSizeCategoryExtraExtraLarge, @"XXXL": UIContentSizeCategoryExtraExtraExtraLarge, @"AX1": UIContentSizeCategoryAccessibilityMedium, @"AX2": UIContentSizeCategoryAccessibilityLarge, @"AX3": UIContentSizeCategoryAccessibilityExtraLarge, @"AX4": UIContentSizeCategoryAccessibilityExtraExtraLarge, @"AX5": UIContentSizeCategoryAccessibilityExtraExtraExtraLarge};
  w.traitOverrides.preferredContentSizeCategory = sizes[Arg(@"size", @"L")];
  w.traitOverrides.userInterfaceStyle = Num(@"dark", 0) ? UIUserInterfaceStyleDark : UIUserInterfaceStyleLight;
  w.traitOverrides.accessibilityContrast = Num(@"contrast", 0) ? UIAccessibilityContrastHigh : UIAccessibilityContrastNormal;
  if (Num(@"elevated", 0)) w.traitOverrides.userInterfaceLevel = UIUserInterfaceLevelElevated;
  if (Num(@"rtl", 0)) { w.traitOverrides.layoutDirection = UITraitEnvironmentLayoutDirectionRightToLeft; UIView.appearance.semanticContentAttribute = UISemanticContentAttributeForceRightToLeft; }
  w.rootViewController = [Page new]; [w makeKeyAndVisible];
}
@end

int main(int c, char **v) { @autoreleasepool { return UIApplicationMain(c, v, nil, @"App"); } }
