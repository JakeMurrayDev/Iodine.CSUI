#import "Specimens.h"

static UISwitch *Switch(BOOL on) { UISwitch *s = [UISwitch new]; s.on = on; return s; }
static UISlider *Slider(float value) { UISlider *s = [UISlider new]; s.maximumValue = 100; s.value = value; return s; }
static UISegmentedControl *Segments(NSArray *titles, int chosen) { UISegmentedControl *s = [[UISegmentedControl alloc] initWithItems:titles]; s.selectedSegmentIndex = chosen; return s; }
static UIPageControl *Pages(int count, int at) { UIPageControl *p = [UIPageControl new]; p.numberOfPages = count; p.currentPage = at; return p; }
static UIActivityIndicatorView *Activity(UIActivityIndicatorViewStyle style) { UIActivityIndicatorView *a = [[UIActivityIndicatorView alloc] initWithActivityIndicatorStyle:style]; [a startAnimating]; return a; }

// How much of its colour each of the eight spokes has in one of the pictures an activity indicator turns by, from the top on.
static NSString *Spokes(CGImageRef picture) {
  int w = (int)CGImageGetWidth(picture), h = (int)CGImageGetHeight(picture); NSMutableData *d = [NSMutableData dataWithLength:w * h * 4]; unsigned char *p = d.mutableBytes;
  CGColorSpaceRef rgb = CGColorSpaceCreateDeviceRGB(); CGContextRef c = CGBitmapContextCreate(p, w, h, 8, w * 4, rgb, (CGBitmapInfo)kCGImageAlphaPremultipliedLast); CGContextDrawImage(c, CGRectMake(0, 0, w, h), picture); CGContextRelease(c); CGColorSpaceRelease(rgb);
  NSMutableString *s = [NSMutableString string];
  for (int k = 0; k < 8; k++) { int x = (int)(w / 2.0 + w * 0.31 * sin(k * M_PI / 4)), y = (int)(h / 2.0 - h * 0.31 * cos(k * M_PI / 4)); [s appendFormat:@"%.3f ", p[(y * w + x) * 4 + 3] / 255.0]; }
  return s;
}

__attribute__((constructor)) static void Values(void) {
  Specimen(@"toggles", @"toggle-on", 0, ^{ return Switch(YES); });
  Beside(@"toggles", @"toggle-off", 0, ^{ return Switch(NO); });
  Beside(@"toggles", @"toggle-on-disabled", 0, ^{ UISwitch *s = Switch(YES); s.enabled = NO; return s; });
  Beside(@"toggles", @"toggle-off-disabled", 0, ^{ UISwitch *s = Switch(NO); s.enabled = NO; return s; });
  Specimen(@"toggles", @"toggle-on-pressed", 0, ^{ UISwitch *s = Switch(YES); s.highlighted = YES; return s; });
  Beside(@"toggles", @"toggle-off-pressed", 0, ^{ UISwitch *s = Switch(NO); s.highlighted = YES; return s; });
  Specimen(@"sliders", @"slider", 300, ^{ return Slider(30); });
  Specimen(@"sliders", @"slider-empty", 300, ^{ return Slider(0); });
  Specimen(@"sliders", @"slider-full", 300, ^{ return Slider(100); });
  Specimen(@"sliders", @"slider-disabled", 300, ^{ UISlider *s = Slider(30); s.enabled = NO; return s; });
  Specimen(@"sliders", @"slider-pressed", 300, ^{ UISlider *s = Slider(30); s.highlighted = YES; return s; });
  Specimen(@"steppers", @"stepper", 0, ^{ UIStepper *s = [UIStepper new]; s.value = 5; return s; });
  Beside(@"steppers", @"stepper-at-least", 0, ^{ UIStepper *s = [UIStepper new]; s.value = 0; return s; });
  Specimen(@"steppers", @"stepper-disabled", 0, ^{ UIStepper *s = [UIStepper new]; s.value = 5; s.enabled = NO; return s; });
  Beside(@"steppers", @"stepper-pressed", 0, ^{ UIStepper *s = [UIStepper new]; s.value = 5; s.highlighted = YES; return s; });
  Specimen(@"segments", @"segments-3", 300, ^{ return Segments(@[@"Day", @"Week", @"Month"], 1); });
  Specimen(@"segments", @"segments-first", 300, ^{ return Segments(@[@"Day", @"Week", @"Month"], 0); });
  Specimen(@"segments", @"segments-natural", 0, ^{ return Segments(@[@"Day", @"Week", @"Month"], 1); });
  Specimen(@"segments", @"segments-5", 362, ^{ return Segments(@[@"One", @"Two", @"Three", @"Four", @"Five"], 4); });
  Specimen(@"segments", @"segments-disabled", 300, ^{ UISegmentedControl *s = Segments(@[@"Day", @"Week", @"Month"], 1); s.enabled = NO; return s; });
  Specimen(@"segments", @"segments-pressed", 300, ^{ UISegmentedControl *s = Segments(@[@"Day", @"Week", @"Month"], 1); s.highlighted = YES; return s; });
  Specimen(@"pages", @"pages-5", 0, ^{ return Pages(5, 1); });
  Specimen(@"pages", @"pages-prominent", 0, ^{ UIPageControl *p = Pages(5, 1); p.backgroundStyle = UIPageControlBackgroundStyleProminent; return p; });
  Specimen(@"pages", @"pages-20", 200, ^{ return Pages(20, 9); });
  Specimen(@"progress", @"progress-30", 300, ^{ UIProgressView *p = [[UIProgressView alloc] initWithProgressViewStyle:UIProgressViewStyleDefault]; p.progress = 0.3; return p; });
  Specimen(@"progress", @"progress-0", 300, ^{ UIProgressView *p = [[UIProgressView alloc] initWithProgressViewStyle:UIProgressViewStyleDefault]; p.progress = 0; return p; });
  Specimen(@"progress", @"progress-100", 300, ^{ UIProgressView *p = [[UIProgressView alloc] initWithProgressViewStyle:UIProgressViewStyleDefault]; p.progress = 1; return p; });
  Specimen(@"progress", @"activity", 0, ^{ return Activity(UIActivityIndicatorViewStyleMedium); });
  Beside(@"progress", @"activity-large", 0, ^{ return Activity(UIActivityIndicatorViewStyleLarge); });

  Motion(@"toggle", ^(UIView *root, void (^done)(void)) {
    UISwitch *s = Switch(NO); s.center = CGPointMake(100, 200); [root addSubview:s]; [root layoutIfNeeded];
    __block void (^all)(UIView *, int); __block __weak void (^weak)(UIView *, int);
    weak = all = ^(UIView *v, int depth) { Follow([NSString stringWithFormat:@"%*s%@", depth, "", NSStringFromClass(v.class)], v.layer, 1.2); for (UIView *c in v.subviews) weak(c, depth + 1); };
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.3 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ all(s, 0); [s setOn:YES animated:YES]; });
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1.8 * NSEC_PER_SEC), dispatch_get_main_queue(), done);
  });
  Motion(@"segments", ^(UIView *root, void (^done)(void)) {
    UISegmentedControl *s = Segments(@[@"Day", @"Week", @"Month"], 0); s.frame = CGRectMake(20, 200, 300, 32); [root addSubview:s]; [root layoutIfNeeded];
    __block void (^all)(UIView *, int); __block __weak void (^weak)(UIView *, int);
    weak = all = ^(UIView *v, int depth) { Follow([NSString stringWithFormat:@"%*s%@", depth, "", NSStringFromClass(v.class)], v.layer, 1.2); for (UIView *c in v.subviews) weak(c, depth + 1); };
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.3 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ all(s, 0); [UIView animateWithDuration:0 animations:^{}]; s.selectedSegmentIndex = 2; });
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1.8 * NSEC_PER_SEC), dispatch_get_main_queue(), done);
  });
  Motion(@"press-glass", ^(UIView *root, void (^done)(void)) {
    UIButtonConfiguration *c = [UIButtonConfiguration glassButtonConfiguration]; c.title = @"Button"; UIButton *b = [UIButton buttonWithConfiguration:c primaryAction:nil]; b.frame = CGRectMake(100, 200, 75, 34.33); [root addSubview:b]; [root layoutIfNeeded];
    __block void (^all)(UIView *, int); __block __weak void (^weak)(UIView *, int);
    weak = all = ^(UIView *v, int depth) { Follow([NSString stringWithFormat:@"%*s%@", depth, "", NSStringFromClass(v.class)], v.layer, 2.2); for (UIView *c in v.subviews) weak(c, depth + 1); };
    all(b, 0); b.highlighted = YES;
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1.2 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ b.highlighted = NO; });
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 2.4 * NSEC_PER_SEC), dispatch_get_main_queue(), done);
  });
  Motion(@"activity", ^(UIView *root, void (^done)(void)) {
    UIActivityIndicatorView *a = Activity(UIActivityIndicatorViewStyleLarge); a.center = CGPointMake(100, 200); [root addSubview:a];
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.3 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{
      __block void (^all)(CALayer *, int); __block __weak void (^weak)(CALayer *, int);
      weak = all = ^(CALayer *l, int depth) { Say(@"%*s%@ %@ %@", depth * 2, "", l, NSStringFromCGRect(l.frame), l.contents); for (NSString *k in l.animationKeys) { CAAnimation *n = [l animationForKey:k]; Say(@"%*s  %@: %@ duration %g repeat %g", depth * 2, "", k, n, n.duration, n.repeatCount); if ([n isKindOfClass:CAKeyframeAnimation.class]) { CAKeyframeAnimation *f = (id)n; Say(@"   values %lu %@ mode %@", f.values.count, f.keyPath, f.calculationMode); for (id picture in f.values) Say(@"   %@", Spokes((__bridge CGImageRef)picture)); } } for (CALayer *c in l.sublayers) weak(c, depth + 1); };
      all(a.layer, 0); done(); });
  });
}
