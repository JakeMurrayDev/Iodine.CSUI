// A picture and the numbers of UIKit's own controls, for the iPhone skin to be measured against.
// See docs/design/skins.md, "Measuring".
#import <UIKit/UIKit.h>

/// The launch argument -name value, or a default.
NSString *Arg(NSString *name, NSString *otherwise);
double Num(NSString *name, double otherwise);

/// Adds a specimen to a page. Its view is made on the page, with the page's traits, and placed under the last one.
/// width: 0 for the size the view asks for, else the width it is given. The names are those of the skin's specimens
/// in samples/Iodine.CSUI.Playground/Phone/Specimens*.cs.
void Specimen(NSString *page, NSString *name, CGFloat width, UIView *(^make)(void));

/// The same, side by side with the one before it.
void Beside(NSString *page, NSString *name, CGFloat width, UIView *(^make)(void));

/// What a page does once it shows, such as pressing something and following it: it writes its numbers with Say.
void Motion(NSString *name, void (^run)(UIView *root, void (^done)(void)));

/// What a page opens over itself as it shows, such as a menu. The page is then one specimen, as large as the screen, by the page's name.
void Opens(NSString *page, void (^run)(UIView *root));

/// Writes a line of the measuring's text.
void Say(NSString *format, ...) NS_FORMAT_FUNCTION(1, 2);

/// Follows a view (or a layer) for some seconds, and says its frame in the window, opacity and corners each frame it changes.
void Follow(NSString *name, CALayer *layer, double seconds);

NSString *Hex(UIColor *color, UITraitCollection *traits);
