#import "Specimens.h"

static UITextField *Field(NSString *text, NSString *placeholder, UITextBorderStyle border) { UITextField *f = [UITextField new]; f.text = text; f.placeholder = placeholder; f.borderStyle = border; f.font = [UIFont preferredFontForTextStyle:UIFontTextStyleBody]; f.adjustsFontForContentSizeCategory = YES; return f; }

__attribute__((constructor)) static void Fields(void) {
  Specimen(@"fields", @"field", 300, ^{ return Field(@"Ada", nil, UITextBorderStyleRoundedRect); });
  Specimen(@"fields", @"field-empty", 300, ^{ return Field(nil, @"Name", UITextBorderStyleRoundedRect); });
  Specimen(@"fields", @"field-disabled", 300, ^{ UITextField *f = Field(@"Ada", nil, UITextBorderStyleRoundedRect); f.enabled = NO; return f; });
  Specimen(@"fields", @"field-plain", 300, ^{ return Field(@"Ada", nil, UITextBorderStyleNone); });
  Specimen(@"fields", @"field-secure", 300, ^{ UITextField *f = Field(@"secret", nil, UITextBorderStyleRoundedRect); f.secureTextEntry = YES; return f; });
  Specimen(@"fields", @"field-clear", 300, ^{ UITextField *f = Field(@"Ada", nil, UITextBorderStyleRoundedRect); f.clearButtonMode = UITextFieldViewModeAlways; return f; });
  Specimen(@"fields", @"text-area", 300, ^{ UITextView *t = [UITextView new]; t.text = @"A text view with two lines of text, which wrap."; t.font = [UIFont preferredFontForTextStyle:UIFontTextStyleBody]; t.scrollEnabled = NO; return t; });
  Specimen(@"searches", @"search", 362, ^{ UISearchBar *s = [UISearchBar new]; s.placeholder = @"Search"; s.searchBarStyle = UISearchBarStyleMinimal; return s; });
  Specimen(@"searches", @"search-text", 362, ^{ UISearchBar *s = [UISearchBar new]; s.text = @"Ada"; s.searchBarStyle = UISearchBarStyleMinimal; return s; });
  Specimen(@"searches", @"search-field", 330, ^{ UISearchTextField *s = [UISearchTextField new]; s.placeholder = @"Search"; return s; });
  Specimen(@"searches", @"search-field-text", 330, ^{ UISearchTextField *s = [UISearchTextField new]; s.text = @"Ada"; return s; });
  Specimen(@"labels", @"label-body-2", 200, ^{ UILabel *l = [UILabel new]; l.numberOfLines = 0; l.font = [UIFont preferredFontForTextStyle:UIFontTextStyleBody]; l.text = @"A label with two lines of text, which wrap."; return l; });
  NSArray *styles = @[UIFontTextStyleLargeTitle, UIFontTextStyleTitle1, UIFontTextStyleTitle2, UIFontTextStyleTitle3, UIFontTextStyleHeadline, UIFontTextStyleBody, UIFontTextStyleCallout, UIFontTextStyleSubheadline, UIFontTextStyleFootnote, UIFontTextStyleCaption1, UIFontTextStyleCaption2];
  NSArray *names = @[@"large-title", @"title-1", @"title-2", @"title-3", @"headline", @"body", @"callout", @"subheadline", @"footnote", @"caption-1", @"caption-2"];
  for (int i = 0; i < 11; i++) Specimen(@"labels", [@"label-" stringByAppendingString:names[i]], 0, ^{ UILabel *l = [UILabel new]; l.font = [UIFont preferredFontForTextStyle:styles[i]]; l.text = @"The quick brown fox"; return l; });
  Specimen(@"tab-badges", @"badge-tabs", 362, ^{ UITabBar *b = [UITabBar new]; UITabBarItem *a = [[UITabBarItem alloc] initWithTitle:@"One" image:[UIImage systemImageNamed:@"star"] tag:0], *c = [[UITabBarItem alloc] initWithTitle:@"Two" image:[UIImage systemImageNamed:@"star"] tag:1]; a.badgeValue = @"3"; c.badgeValue = @"128"; b.items = @[a, c]; b.selectedItem = a; return b; });
}
