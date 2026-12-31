#import "Specimens.h"
#import <CoreText/CoreText.h>

/// How much UIKit adds after each letter of the system font at a size, in points: a line of ten against the letter's own width.
__attribute__((constructor)) static void Tracking(void) {
  Motion(@"tracking", ^(UIView *root, void (^done)(void)) {
    for (int size = 8; size <= 80; size++) for (int w = 0; w < 2; w++) {
      UIFont *f = [UIFont systemFontOfSize:size weight:w ? UIFontWeightSemibold : UIFontWeightRegular];
      CTLineRef l = CTLineCreateWithAttributedString((__bridge CFAttributedStringRef)[[NSAttributedString alloc] initWithString:@"HHHHHHHHHH" attributes:@{NSFontAttributeName: f}]);
      double width = CTLineGetTypographicBounds(l, NULL, NULL, NULL); CFRelease(l);
      UniChar h = 'H'; CGGlyph g; CGSize a; CTFontGetGlyphsForCharacters((__bridge CTFontRef)f, &h, &g, 1); 
      CGFontRef c = CTFontCopyGraphicsFont((__bridge CTFontRef)f, NULL); int units; CGFontGetGlyphAdvances(c, &g, 1, &units); a.width = units * (double)size / CGFontGetUnitsPerEm(c); CGFontRelease(c);
      Say(@"%d %@ %.4f", size, w ? @"semibold" : @"regular", width / 10 - a.width);
    }
    done();
  });
}

/// The system's colours in each pair of traits that changes them, and the text styles at each text size.
__attribute__((constructor)) static void Tokens(void) {
  Motion(@"tokens", ^(UIView *root, void (^done)(void)) {
    NSArray *names = @[@"systemBackground", @"secondarySystemBackground", @"tertiarySystemBackground", @"systemGroupedBackground", @"secondarySystemGroupedBackground", @"tertiarySystemGroupedBackground",
      @"label", @"secondaryLabel", @"tertiaryLabel", @"quaternaryLabel", @"placeholderText", @"link", @"separator", @"opaqueSeparator",
      @"systemFill", @"secondarySystemFill", @"tertiarySystemFill", @"quaternarySystemFill",
      @"systemGray", @"systemGray2", @"systemGray3", @"systemGray4", @"systemGray5", @"systemGray6",
      @"systemRed", @"systemOrange", @"systemYellow", @"systemGreen", @"systemMint", @"systemTeal", @"systemCyan", @"systemBlue", @"systemIndigo", @"systemPurple", @"systemPink", @"systemBrown", @"tint"];
    Say(@"color light dark light-contrast dark-contrast dark-elevated dark-contrast-elevated");
    for (NSString *n in names) {
      NSMutableString *s = [n mutableCopy]; UIColor *c = [n isEqual:@"tint"] ? root.tintColor : [UIColor valueForKey:[n stringByAppendingString:@"Color"]];
      int k[][3] = {{1, 0, 0}, {2, 0, 0}, {1, 1, 0}, {2, 1, 0}, {2, 0, 1}, {2, 1, 1}};
      for (int i = 0; i < 6; i++) { int *q = k[i]; UITraitCollection *t = [UITraitCollection traitCollectionWithTraits:^(id<UIMutableTraits> m) { m.userInterfaceStyle = q[0]; m.accessibilityContrast = q[1]; m.userInterfaceLevel = q[2]; }]; [s appendFormat:@" %@", Hex(c, t)]; }
      Say(@"%@", s);
    }
    NSDictionary *styles = @{@"0LargeTitle": UIFontTextStyleLargeTitle, @"1Title1": UIFontTextStyleTitle1, @"2Title2": UIFontTextStyleTitle2, @"3Title3": UIFontTextStyleTitle3, @"4Headline": UIFontTextStyleHeadline, @"5Body": UIFontTextStyleBody, @"6Callout": UIFontTextStyleCallout, @"7Subheadline": UIFontTextStyleSubheadline, @"8Footnote": UIFontTextStyleFootnote, @"9Caption1": UIFontTextStyleCaption1, @"9Caption2": UIFontTextStyleCaption2};
    NSArray *sizes = @[UIContentSizeCategoryExtraSmall, UIContentSizeCategorySmall, UIContentSizeCategoryMedium, UIContentSizeCategoryLarge, UIContentSizeCategoryExtraLarge, UIContentSizeCategoryExtraExtraLarge, UIContentSizeCategoryExtraExtraExtraLarge, UIContentSizeCategoryAccessibilityMedium, UIContentSizeCategoryAccessibilityLarge, UIContentSizeCategoryAccessibilityExtraLarge, UIContentSizeCategoryAccessibilityExtraExtraLarge, UIContentSizeCategoryAccessibilityExtraExtraExtraLarge];
    for (int bold = 0; bold < 2; bold++) for (NSString *k in [styles.allKeys sortedArrayUsingSelector:@selector(compare:)]) {
      NSMutableString *s = [NSMutableString stringWithFormat:@"%@%@", k, bold ? @" bold" : @""];
      for (NSString *z in sizes) {
        UIFontDescriptor *d = [UIFontDescriptor preferredFontDescriptorWithTextStyle:styles[k] compatibleWithTraitCollection:[UITraitCollection traitCollectionWithPreferredContentSizeCategory:z]];
        if (bold) d = [d fontDescriptorWithSymbolicTraits:UIFontDescriptorTraitBold];
        UIFont *f = [UIFont fontWithDescriptor:d size:0]; [s appendFormat:@" %g/%.4g+%.4g", f.pointSize, f.lineHeight, f.leading];
        if (z == UIContentSizeCategoryLarge) [s appendFormat:@"(%@)", [[f.fontDescriptor objectForKey:UIFontDescriptorTraitsAttribute] valueForKey:UIFontWeightTrait]];
      }
      Say(@"%@", s);
    }
    done();
  });
}
