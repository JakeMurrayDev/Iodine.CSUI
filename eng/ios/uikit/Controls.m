#import "Specimens.h"

static UIButton *Button(UIButtonConfiguration *c, NSString *title, UIButtonConfigurationSize size) {
  c.title = title; c.buttonSize = size; return [UIButton buttonWithConfiguration:c primaryAction:nil];
}

__attribute__((constructor)) static void Buttons(void) {
  struct { NSString *name; SEL make; } kinds[] = {
    {@"plain", @selector(plainButtonConfiguration)}, {@"gray", @selector(grayButtonConfiguration)}, {@"tinted", @selector(tintedButtonConfiguration)}, {@"filled", @selector(filledButtonConfiguration)},
    {@"glass", @selector(glassButtonConfiguration)}, {@"prominent-glass", @selector(prominentGlassButtonConfiguration)}, {@"clear-glass", @selector(clearGlassButtonConfiguration)}, {@"prominent-clear-glass", @selector(prominentClearGlassButtonConfiguration)}};
  for (int i = 0; i < 8; i++) {
    NSString *k = kinds[i].name; SEL s = kinds[i].make;
    UIButtonConfiguration *(^make)(void) = ^{ return ((id (*)(id, SEL))[UIButtonConfiguration.class methodForSelector:s])(UIButtonConfiguration.class, s); };
    Specimen(@"buttons", [@"button-" stringByAppendingString:k], 0, ^{ return Button(make(), @"Button", UIButtonConfigurationSizeMedium); });
    Beside(@"buttons", [NSString stringWithFormat:@"button-%@-disabled", k], 0, ^{ UIButton *b = Button(make(), @"Button", UIButtonConfigurationSizeMedium); b.enabled = NO; return b; });
    Beside(@"buttons", [NSString stringWithFormat:@"button-%@-destructive", k], 0, ^{ UIButton *b = Button(make(), @"Button", UIButtonConfigurationSizeMedium); b.role = UIButtonRoleDestructive; return b; });
    Beside(@"buttons", [NSString stringWithFormat:@"button-%@-pressed", k], 0, ^{ UIButton *b = Button(make(), @"Button", UIButtonConfigurationSizeMedium); b.highlighted = YES; return b; });
  }
  struct { NSString *name; UIButtonConfigurationSize size; } sizes[] = {{@"mini", UIButtonConfigurationSizeMini}, {@"small", UIButtonConfigurationSizeSmall}, {@"medium", UIButtonConfigurationSizeMedium}, {@"large", UIButtonConfigurationSizeLarge}};
  for (int i = 0; i < 4; i++) {
    NSString *k = sizes[i].name; UIButtonConfigurationSize z = sizes[i].size;
    Specimen(@"button-sizes", [@"button-filled-" stringByAppendingString:k], 0, ^{ return Button([UIButtonConfiguration filledButtonConfiguration], @"Button", z); });
    Beside(@"button-sizes", [@"button-glass-" stringByAppendingString:k], 0, ^{ return Button([UIButtonConfiguration glassButtonConfiguration], @"Button", z); });
    Beside(@"button-sizes", [@"button-plain-" stringByAppendingString:k], 0, ^{ return Button([UIButtonConfiguration plainButtonConfiguration], @"Button", z); });
    Specimen(@"button-sizes", [@"button-icon-" stringByAppendingString:k], 0, ^{ UIButtonConfiguration *c = [UIButtonConfiguration grayButtonConfiguration]; c.image = [UIImage systemImageNamed:@"plus"]; c.imagePadding = 8; return Button(c, @"Add", z); });
    Beside(@"button-sizes", [@"button-only-icon-" stringByAppendingString:k], 0, ^{ UIButtonConfiguration *c = [UIButtonConfiguration filledButtonConfiguration]; c.image = [UIImage systemImageNamed:@"plus"]; return Button(c, nil, z); });
    Beside(@"button-sizes", [@"button-only-icon-glass-" stringByAppendingString:k], 0, ^{ UIButtonConfiguration *c = [UIButtonConfiguration glassButtonConfiguration]; c.image = [UIImage systemImageNamed:@"plus"]; return Button(c, nil, z); });
    Beside(@"button-sizes", [@"button-busy-" stringByAppendingString:k], 0, ^{ UIButtonConfiguration *c = [UIButtonConfiguration grayButtonConfiguration]; c.showsActivityIndicator = YES; c.imagePadding = 8; return Button(c, @"Busy", z); });
  }
  Specimen(@"button-more", @"button-subtitle", 0, ^{ UIButtonConfiguration *c = [UIButtonConfiguration filledButtonConfiguration]; c.subtitle = @"Subtitle"; return Button(c, @"Title", UIButtonConfigurationSizeLarge); });
  Specimen(@"button-more", @"button-wide", 362, ^{ return Button([UIButtonConfiguration filledButtonConfiguration], @"Continue", UIButtonConfigurationSizeLarge); });
  Specimen(@"button-more", @"button-wide-glass", 362, ^{ return Button([UIButtonConfiguration prominentGlassButtonConfiguration], @"Continue", UIButtonConfigurationSizeLarge); });
  Specimen(@"button-more", @"button-system", 0, ^{ UIButton *b = [UIButton buttonWithType:UIButtonTypeSystem]; [b setTitle:@"System" forState:0]; return b; });
}
