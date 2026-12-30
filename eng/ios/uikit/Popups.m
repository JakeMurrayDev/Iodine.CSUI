#import "Specimens.h"

// Menus, alerts and popovers, opened as the page shows. A page of these is one specimen as large as the screen.
static UIViewController *Host(UIView *v) { UIResponder *r = v; while (r && ![r isKindOfClass:UIViewController.class]) r = r.nextResponder; return (id)r; }
static UIImage *Symbol(NSString *n) { return [UIImage systemImageNamed:n]; }
static UIAction *Item(NSString *title, NSString *symbol) { return [UIAction actionWithTitle:title image:symbol ? Symbol(symbol) : nil identifier:nil handler:^(UIAction *a) { }]; }
static UIMenu *Inline(NSString *title, NSArray *items) { return [UIMenu menuWithTitle:title image:nil identifier:nil options:UIMenuOptionsDisplayInline children:items]; }

static UIButton *Opener(NSString *title, UIMenu *menu, BOOL choosing) {
  UIButtonConfiguration *c = UIButtonConfiguration.grayButtonConfiguration; c.title = title;
  UIButton *b = [UIButton buttonWithConfiguration:c primaryAction:nil]; b.menu = menu; b.showsMenuAsPrimaryAction = YES; b.changesSelectionAsPrimaryAction = choosing; return b;
}
static UIMenu *Actions(void) {
  UIAction *off = Item(@"Move", @"folder"); off.attributes = UIMenuElementAttributesDisabled; UIAction *gone = Item(@"Delete", @"trash"); gone.attributes = UIMenuElementAttributesDestructive;
  return [UIMenu menuWithTitle:@"" children:@[Item(@"Copy", @"doc.on.doc"), Item(@"Duplicate", @"plus.square.on.square"), off, [UIMenu menuWithTitle:@"Sort By" image:Symbol(@"arrow.up.arrow.down") identifier:nil options:0 children:@[Item(@"Name", nil), Item(@"Date", nil)]], Inline(@"", @[gone])]];
}
static UIMenu *Plain(void) { return [UIMenu menuWithTitle:@"" children:@[Item(@"Copy", nil), Item(@"Duplicate", nil), Item(@"Move", nil)]]; }
static UIMenu *Checks(void) {
  UIAction *on = Item(@"Name", nil), *off = Item(@"Date Modified", nil), *grid = Item(@"Show Hidden Files", nil); on.state = UIMenuElementStateOn; grid.state = UIMenuElementStateOn; grid.subtitle = @"In this folder only";
  return [UIMenu menuWithTitle:@"" children:@[Inline(@"Sort By", @[on, off, Item(@"Size", nil)]), Inline(@"", @[grid])]];
}
static UIMenu *Choices(void) { UIAction *on = Item(@"Weekly", nil); on.state = UIMenuElementStateOn; return [UIMenu menuWithTitle:@"" image:nil identifier:nil options:UIMenuOptionsSingleSelection children:@[Item(@"Daily", nil), on, Item(@"Monthly", nil)]]; }

static UIButton *FindButton(UIView *v) { if ([v isKindOfClass:UIButton.class]) return (id)v; for (UIView *c in v.subviews) { UIButton *b = FindButton(c); if (b) return b; } return nil; }
static void OpenMenu(UIView *root) { [FindButton(root) performPrimaryAction]; }

static UIAlertController *Alert(NSString *title, NSString *message, UIAlertControllerStyle style, NSArray *actions, int preferred) {
  UIAlertController *a = [UIAlertController alertControllerWithTitle:title message:message preferredStyle:style];
  for (NSString *t in actions) [a addAction:[UIAlertAction actionWithTitle:t style:[t isEqual:@"Cancel"] ? UIAlertActionStyleCancel : [t hasPrefix:@"Delete"] ? UIAlertActionStyleDestructive : UIAlertActionStyleDefault handler:nil]];
  if (preferred >= 0) a.preferredAction = a.actions[preferred]; return a;
}
static UIAlertController *TwoButtons(void) { return Alert(@"Allow Notifications?", @"You can change this later in Settings.", UIAlertControllerStyleAlert, @[@"Cancel", @"Allow"], 1); }
static void Show(UIView *root, UIViewController *c) { [Host(root) presentViewController:c animated:YES completion:nil]; }

static UIButton *Source(void) { UIButtonConfiguration *c = UIButtonConfiguration.grayButtonConfiguration; c.title = @"Options"; return [UIButton buttonWithConfiguration:c primaryAction:nil]; }
@interface Kept : NSObject <UIPopoverPresentationControllerDelegate> @end
@implementation Kept - (UIModalPresentationStyle)adaptivePresentationStyleForPresentationController:(UIPresentationController *)c traitCollection:(UITraitCollection *)t { return UIModalPresentationNone; } @end
static Kept *s_kept;

static void AddOpener(NSString *page, NSString *title, UIMenu *(^menu)(void), BOOL choosing) { Specimen(page, @"opener", 0, ^{ return Opener(title, menu(), choosing); }); Opens(page, ^(UIView *root) { OpenMenu(root); }); }
static void AddAlert(NSString *page, UIAlertController *(^make)(void)) { Opens(page, ^(UIView *root) { Show(root, make()); }); }

__attribute__((constructor)) static void Popups(void) {
  AddOpener(@"menu", @"Options", ^{ return Actions(); }, NO);
  AddOpener(@"menu-plain", @"Options", ^{ return Plain(); }, NO);
  AddOpener(@"menu-checks", @"Options", ^{ return Checks(); }, NO);
  AddOpener(@"menu-choices", @"Options", ^{ return Choices(); }, YES);
  AddAlert(@"alert", ^{ return TwoButtons(); });
  AddAlert(@"alert-one", ^{ return Alert(@"No Connection", @"Check your network and try again.", UIAlertControllerStyleAlert, @[@"OK"], -1); });
  AddAlert(@"alert-three", ^{ return Alert(@"Delete “Holiday”?", @"The album is deleted from all your devices. This can’t be undone.", UIAlertControllerStyleAlert, @[@"Delete Album", @"Delete Album and Photos", @"Cancel"], -1); });
  AddAlert(@"alert-title", ^{ return Alert(@"Discard Changes?", nil, UIAlertControllerStyleAlert, @[@"Cancel", @"Delete"], -1); });
  AddAlert(@"alert-field", ^{ UIAlertController *a = Alert(@"New Folder", @"Enter a name for this folder.", UIAlertControllerStyleAlert, @[@"Cancel", @"Save"], 1); [a addTextFieldWithConfigurationHandler:^(UITextField *f) { f.placeholder = @"Name"; }]; return a; });
  AddAlert(@"sheet", ^{ return Alert(@"Delete this photo?", @"It is deleted from all your devices.", UIAlertControllerStyleActionSheet, @[@"Delete Photo", @"Hide Photo", @"Cancel"], -1); });
  Specimen(@"sheet-source", @"source", 0, ^{ return Source(); });
  Opens(@"sheet-source", ^(UIView *root) { UIAlertController *a = Alert(nil, nil, UIAlertControllerStyleActionSheet, @[@"Delete Photo", @"Hide Photo", @"Cancel"], -1); a.popoverPresentationController.sourceView = FindButton(root); Show(root, a); });
  Specimen(@"popover", @"source", 0, ^{ return Source(); });
  Opens(@"popover", ^(UIView *root) {
    UIViewController *c = [UIViewController new]; c.preferredContentSize = CGSizeMake(240, 160); c.modalPresentationStyle = UIModalPresentationPopover; s_kept = [Kept new];
    c.popoverPresentationController.delegate = s_kept; c.popoverPresentationController.sourceView = FindButton(root); Show(root, c);
  });
  Specimen(@"date-open", @"source", 0, ^{ UIDatePicker *d = [UIDatePicker new]; d.locale = [NSLocale localeWithLocaleIdentifier:@"en_US"]; d.timeZone = [NSTimeZone timeZoneWithName:@"UTC"]; d.preferredDatePickerStyle = UIDatePickerStyleCompact; d.datePickerMode = UIDatePickerModeDate; d.date = [NSDate dateWithTimeIntervalSince1970:1741858200]; return d; });
  Opens(@"date-open", ^(UIView *root) { [FindButton(root) sendActionsForControlEvents:UIControlEventTouchUpInside]; [FindButton(root) performPrimaryAction]; });

  Motion(@"alert", ^(UIView *root, void (^done)(void)) {
    UIAlertController *a = TwoButtons(); Show(root, a);
    dispatch_async(dispatch_get_main_queue(), ^{ Follow(@"alert", a.view.layer, 1.2); for (UIView *v in a.view.superview.subviews) if (v != a.view) Follow(@"behind", v.layer, 1.2); });
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1.3 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ UIView *v = a.view; Say(@"leaves"); Follow(@"alert", v.layer, 0.8); [a dismissViewControllerAnimated:YES completion:nil]; });
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 2.4 * NSEC_PER_SEC), dispatch_get_main_queue(), done);
  });
}
