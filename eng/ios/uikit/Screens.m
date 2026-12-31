#import "Specimens.h"

/// A box at the left edge of the screen for a specimen as wide as the screen, with the controller it shows as a child of the page's.
@interface Stage : UIView @property (nonatomic, strong) UIViewController *shown; @property (copy) void (^then)(void); @property CGFloat at; @end
@implementation Stage
- (void)didMoveToWindow {
  [super didMoveToWindow]; if (!self.window) return;
  UIResponder *r = self.superview; while (r && ![r isKindOfClass:UIViewController.class]) r = r.nextResponder;
  UIViewController *page = (id)r;
  if (self.shown && self.shown.parentViewController != page) { [page addChildViewController:self.shown]; self.shown.view.frame = self.bounds; [self addSubview:self.shown.view]; [self.shown didMoveToParentViewController:page]; }
  dispatch_async(dispatch_get_main_queue(), ^{ CGRect f = self.frame; f.origin.x = 0; f.origin.y = self.at; self.frame = f; if (self.then) self.then(); });
}
@end

static Stage *StageOf(CGFloat width, CGFloat height, UIViewController *shown) {
  Stage *s = [[Stage alloc] initWithFrame:CGRectMake(0, 0, width, height)]; s.tag = 1; s.shown = shown; s.clipsToBounds = YES; return s;
}

static UIViewController *Over(UIView *v) { UIResponder *r = v; while (r && ![r isKindOfClass:UIViewController.class]) r = r.nextResponder; return (id)r; }

/// One row of a list: what it says and what stands at its end.
@interface Line : NSObject @property NSString *title, *second, *value, *image, *ends; @end
@implementation Line @end
static Line *L(NSString *title, NSString *second, NSString *value, NSString *image, NSString *ends) { Line *l = [Line new]; l.title = title; l.second = second; l.value = value; l.image = image; l.ends = ends; return l; }

static NSArray<NSArray<Line *> *> *Lines(void) {
  return @[@[L(@"Title", nil, nil, nil, nil), L(@"With a chevron", nil, nil, nil, @"chevron"), L(@"With an image", nil, nil, @"star", @"chevron"), L(@"With a value", nil, @"Value", nil, @"chevron")],
    @[L(@"Two lines", @"The second line", nil, nil, nil), L(@"Image and two lines", @"The second line", nil, @"star", @"check"), L(@"Detail", nil, nil, nil, @"detail"), L(@"Switch", nil, nil, @"bell", @"switch")]];
}

@interface Rows : UIViewController <UICollectionViewDataSource, UICollectionViewDelegate>
@property UICollectionLayoutListAppearance appearance; @property NSArray<NSArray<Line *> *> *lines; @property UICollectionView *list; @property NSString *header, *footer; @property BOOL editing_, swipes; @end
@implementation Rows
- (void)viewDidLoad {
  [super viewDidLoad]; if (!self.lines) self.lines = Lines();
  UICollectionLayoutListConfiguration *c = [[UICollectionLayoutListConfiguration alloc] initWithAppearance:self.appearance];
  c.headerMode = self.header ? UICollectionLayoutListHeaderModeSupplementary : UICollectionLayoutListHeaderModeNone; c.footerMode = self.footer ? UICollectionLayoutListFooterModeSupplementary : UICollectionLayoutListFooterModeNone;
  if (self.swipes) c.trailingSwipeActionsConfigurationProvider = ^(NSIndexPath *p) {
    UIContextualAction *d = [UIContextualAction contextualActionWithStyle:UIContextualActionStyleDestructive title:@"Delete" handler:^(UIContextualAction *a, UIView *v, void (^done)(BOOL)) { done(NO); }], *f = [UIContextualAction contextualActionWithStyle:UIContextualActionStyleNormal title:@"Flag" handler:^(UIContextualAction *a, UIView *v, void (^done)(BOOL)) { done(YES); }], *m = [UIContextualAction contextualActionWithStyle:UIContextualActionStyleNormal title:@"More" handler:^(UIContextualAction *a, UIView *v, void (^done)(BOOL)) { done(YES); }];
    d.image = p.item % 2 ? [UIImage systemImageNamed:@"trash"] : nil; f.image = p.item % 2 ? [UIImage systemImageNamed:@"flag"] : nil; f.backgroundColor = UIColor.systemOrangeColor; m.image = p.item % 2 ? [UIImage systemImageNamed:@"ellipsis"] : nil;
    return [UISwipeActionsConfiguration configurationWithActions:p.section ? @[d] : p.item == 2 ? @[d, f] : @[d, f, m]];
  };
  self.list = [[UICollectionView alloc] initWithFrame:self.view.bounds collectionViewLayout:[UICollectionViewCompositionalLayout layoutWithListConfiguration:c]];
  self.list.autoresizingMask = UIViewAutoresizingFlexibleWidth | UIViewAutoresizingFlexibleHeight; self.list.dataSource = self; self.list.delegate = self; self.list.showsVerticalScrollIndicator = NO;
  [self.list registerClass:UICollectionViewListCell.class forCellWithReuseIdentifier:@"row"];
  for (NSString *k in @[UICollectionElementKindSectionHeader, UICollectionElementKindSectionFooter]) [self.list registerClass:UICollectionViewListCell.class forSupplementaryViewOfKind:k withReuseIdentifier:k];
  [self.view addSubview:self.list]; self.list.editing = self.editing_;
}
- (NSInteger)numberOfSectionsInCollectionView:(UICollectionView *)c { return self.lines.count; }
- (NSInteger)collectionView:(UICollectionView *)c numberOfItemsInSection:(NSInteger)s { return self.lines[s].count; }
- (UICollectionViewCell *)collectionView:(UICollectionView *)c cellForItemAtIndexPath:(NSIndexPath *)p {
  UICollectionViewListCell *cell = [c dequeueReusableCellWithReuseIdentifier:@"row" forIndexPath:p]; Line *l = self.lines[p.section][p.item];
  UIListContentConfiguration *t = l.value ? [UIListContentConfiguration valueCellConfiguration] : l.second ? [UIListContentConfiguration subtitleCellConfiguration] : [UIListContentConfiguration cellConfiguration];
  t.text = l.title; t.secondaryText = l.value ?: l.second; if (l.image) t.image = [UIImage systemImageNamed:l.image];
  if (Num(@"pad", 0)) { NSDirectionalEdgeInsets m = t.directionalLayoutMargins; m.top += Num(@"pad", 0) / 2; m.bottom += Num(@"pad", 0) / 2; t.directionalLayoutMargins = m; } cell.contentConfiguration = t;
  NSMutableArray *a = [NSMutableArray new];
  if ([l.ends isEqual:@"chevron"]) [a addObject:[UICellAccessoryDisclosureIndicator new]];
  if ([l.ends isEqual:@"check"]) [a addObject:[UICellAccessoryCheckmark new]];
  if ([l.ends isEqual:@"detail"]) [a addObject:[UICellAccessoryDetail new]];
  if ([l.ends isEqual:@"switch"]) { UISwitch *w = [UISwitch new]; w.on = YES; [a addObject:[[UICellAccessoryCustomView alloc] initWithCustomView:w placement:UICellAccessoryPlacementTrailing]]; }
  if (self.editing_) { [a addObject:[UICellAccessoryDelete new]]; [a addObject:[UICellAccessoryReorder new]]; }
  cell.accessories = a; return cell;
}
- (UICollectionReusableView *)collectionView:(UICollectionView *)c viewForSupplementaryElementOfKind:(NSString *)k atIndexPath:(NSIndexPath *)p {
  UICollectionViewListCell *cell = [c dequeueReusableSupplementaryViewOfKind:k withReuseIdentifier:k forIndexPath:p]; BOOL head = k == UICollectionElementKindSectionHeader;
  UIListContentConfiguration *t = head ? [UIListContentConfiguration headerConfiguration] : [UIListContentConfiguration footerConfiguration];
  t.text = head ? self.header : self.footer; cell.contentConfiguration = t; return cell;
}
@end

static UIView *Find(UIView *v, BOOL (^is)(UIView *)) { if (is(v)) return v; for (UIView *c in v.subviews) { UIView *f = Find(c, is); if (f) return f; } return nil; }
static void Swipe(UIView *root, int section, int row);

static UIView *List(UICollectionLayoutListAppearance a, NSString *header, NSString *footer, void (^then)(Rows *)) {
  Rows *r = [Rows new]; r.appearance = a; r.header = header; r.footer = footer; Stage *s = StageOf(402, 804, r); s.at = 0; __weak Rows *w = r; if (then) s.then = ^{ then(w); }; return s;
}

__attribute__((constructor)) static void Lists(void) {
  NSString *foot = @"A footer says what the rows above it do, in as many lines as it takes to say it.";
  Specimen(@"rows-inset", @"rows-inset", 402, ^{ return List(UICollectionLayoutListAppearanceInsetGrouped, @"Header", foot, nil); });
  Specimen(@"rows-grouped", @"rows-grouped", 402, ^{ return List(UICollectionLayoutListAppearanceGrouped, @"Header", foot, nil); });
  Specimen(@"rows-plain", @"rows-plain", 402, ^{ return List(UICollectionLayoutListAppearancePlain, @"Header", foot, nil); });
  Specimen(@"rows-sidebar", @"rows-sidebar", 402, ^{ return List(UICollectionLayoutListAppearanceSidebar, @"Header", nil, nil); });
  Specimen(@"rows-wide", @"rows-wide", 834, ^{ return List(Num(@"plain", 0) ? UICollectionLayoutListAppearancePlain : UICollectionLayoutListAppearanceInsetGrouped, @"Header", foot, nil); });
  Specimen(@"rows-bare", @"rows-bare", 402, ^{ return List(UICollectionLayoutListAppearanceInsetGrouped, nil, nil, nil); });
  Specimen(@"rows-pressed", @"rows-pressed", 402, ^{ return List(UICollectionLayoutListAppearanceInsetGrouped, @"Header", nil, ^(Rows *r) {
    [r.list layoutIfNeeded]; [r.list cellForItemAtIndexPath:[NSIndexPath indexPathForItem:1 inSection:0]].highlighted = YES; [r.list selectItemAtIndexPath:[NSIndexPath indexPathForItem:3 inSection:0] animated:NO scrollPosition:0]; [r.list cellForItemAtIndexPath:[NSIndexPath indexPathForItem:1 inSection:1]].highlighted = YES; }); });
  Specimen(@"rows-chosen-sidebar", @"rows-chosen-sidebar", 402, ^{ return List(UICollectionLayoutListAppearanceSidebar, @"Header", nil, ^(Rows *r) { [r.list selectItemAtIndexPath:[NSIndexPath indexPathForItem:2 inSection:0] animated:NO scrollPosition:0]; }); });
  Specimen(@"rows-editing", @"rows-editing", 402, ^{ Stage *s = (id)List(UICollectionLayoutListAppearanceInsetGrouped, @"Header", nil, nil); ((Rows *)s.shown).editing_ = YES; return (UIView *)s; });
  Specimen(@"swiped", @"swiped", 402, ^{ Stage *s = (id)List(UICollectionLayoutListAppearanceInsetGrouped, @"Header", nil, nil); Rows *r = (id)s.shown; r.editing_ = r.swipes = YES; __weak Stage *w = s; if (!Arg(@"motion", nil)) s.then = ^{ dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.3 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ Swipe(w, (int)Num(@"section", 0), (int)Num(@"row", 1)); }); }; return (UIView *)s; });
}


/// A picture of the page as it is drawn at this moment, beside the text the motion writes.
static void Shoot(UIView *root, NSString *name) {
  UIGraphicsImageRenderer *r = [[UIGraphicsImageRenderer alloc] initWithBounds:root.bounds]; NSData *d = [r PNGDataWithActions:^(UIGraphicsImageRendererContext *c) { [root drawViewHierarchyInRect:root.bounds afterScreenUpdates:NO]; }];
  [d writeToFile:[NSHomeDirectory() stringByAppendingFormat:@"/Documents/%@.png", name] atomically:YES];
}

/// A press on a row's minus sign opens its swipe actions, which nothing else public does.
static void Swipe(UIView *root, int section, int row) {
  UICollectionView *list = (id)Find(root, ^BOOL(UIView *v) { return [v isKindOfClass:UICollectionView.class]; });
  UICollectionViewCell *cell = [list cellForItemAtIndexPath:[NSIndexPath indexPathForItem:row inSection:section]];
  UIView *minus = Find(cell, ^BOOL(UIView *v) { return [v isKindOfClass:UIControl.class] && [v convertPoint:CGPointZero toView:nil].x < 100; });
  Follow(@"cell", cell.layer, 1.2); Follow(@"content", cell.contentView.layer, 1.2);
  [(UIControl *)minus sendActionsForControlEvents:UIControlEventTouchUpInside];
}

__attribute__((constructor)) static void Swipes(void) {
  Motion(@"swipe", ^(UIView *root, void (^done)(void)) {
    Swipe(root, (int)Num(@"section", 0), (int)Num(@"row", 1));
    for (int i = 1; i < 12 && Num(@"shoot", 0); i++) dispatch_after(dispatch_time(DISPATCH_TIME_NOW, i * 0.05 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ Shoot(root, [NSString stringWithFormat:@"swipe-%02d", i]); });
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1.4 * NSEC_PER_SEC), dispatch_get_main_queue(), done);
  });
}

/// A page under a bar: bands of color, so that what a bar does to them can be read, or rows.
@interface Under : UIViewController @property UIScrollView *scroll; @property BOOL plain; @property CGFloat rows; @end
@implementation Under
- (void)viewDidLoad {
  [super viewDidLoad]; self.view.backgroundColor = UIColor.systemBackgroundColor;
  UIScrollView *s = self.scroll = [[UIScrollView alloc] initWithFrame:self.view.bounds]; s.autoresizingMask = UIViewAutoresizingFlexibleWidth | UIViewAutoresizingFlexibleHeight; s.alwaysBounceVertical = YES; s.showsVerticalScrollIndicator = NO; [self.view addSubview:s];
  s.contentSize = CGSizeMake(402, 2400);
  if (!self.plain) for (int i = 0; i < 100; i++) { UIView *v = [[UIView alloc] initWithFrame:CGRectMake(0, i * 24, 1400, 12)]; v.backgroundColor = i % 2 ? UIColor.systemOrangeColor : UIColor.labelColor; [s addSubview:v]; }
  [self setContentScrollView:s forEdge:NSDirectionalRectEdgeAll];
  if (Arg(@"edge", nil)) s.topEdgeEffect.style = s.bottomEdgeEffect.style = [Arg(@"edge", nil) isEqual:@"soft"] ? UIScrollEdgeEffectStyle.softStyle : UIScrollEdgeEffectStyle.hardStyle;
}
@end

static UIBarButtonItem *Item(NSString *image, NSString *title) { return image ? [[UIBarButtonItem alloc] initWithImage:[UIImage systemImageNamed:image] style:UIBarButtonItemStylePlain target:nil action:nil] : [[UIBarButtonItem alloc] initWithTitle:title style:UIBarButtonItemStylePlain target:nil action:nil]; }

static UIView *Bar(CGFloat height, int deep, void (^dress)(Under *page, UINavigationController *n), void (^then)(Under *page, UINavigationController *n)) {
  UINavigationController *n = [UINavigationController new]; NSMutableArray *a = [NSMutableArray new]; Under *top;
  for (int i = 0; i < deep; i++) { top = [Under new]; top.navigationItem.title = i == deep - 1 ? @"Title" : @"Before"; top.plain = Num(@"plain", 0); [a addObject:top]; }
  n.viewControllers = a; dress(top, n); Stage *s = StageOf(Num(@"across", 402), height, n); s.at = 0;
  if (then) s.then = ^{ [n.view layoutIfNeeded]; dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.2 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ then(top, n); }); }; return s;
}
static void Scrolled(Under *p, CGFloat by) { p.scroll.contentOffset = CGPointMake(0, -p.scroll.adjustedContentInset.top + by); }

__attribute__((constructor)) static void NavigationBars(void) {
  void (^large)(Under *, UINavigationController *) = ^(Under *p, UINavigationController *n) { n.navigationBar.prefersLargeTitles = YES; p.navigationItem.rightBarButtonItems = @[Item(@"plus", nil), Item(@"ellipsis", nil)]; };
  Specimen(@"bar-large", @"bar-large", 402, ^{ return Bar(400, 1, large, nil); });
  Specimen(@"bar-large-subtitle", @"bar-large-subtitle", 402, ^{ return Bar(400, 1, ^(Under *p, UINavigationController *n) { large(p, n); p.navigationItem.subtitle = @"Subtitle"; }, nil); });
  Specimen(@"bar-large-scrolled", @"bar-large-scrolled", 402, ^{ return Bar(400, 1, large, ^(Under *p, UINavigationController *n) { Scrolled(p, Num(@"by", 200)); }); });
  Specimen(@"bar-inline", @"bar-inline", 402, ^{ return Bar(400, 1, ^(Under *p, UINavigationController *n) { p.navigationItem.rightBarButtonItem = Item(nil, @"Edit"); }, nil); });
  Specimen(@"bar-back", @"bar-back", 402, ^{ return Bar(400, 2, ^(Under *p, UINavigationController *n) { p.navigationItem.rightBarButtonItems = @[Item(@"plus", nil)]; }, ^(Under *p, UINavigationController *n) { Scrolled(p, Num(@"by", 200)); }); });
  Specimen(@"bar-back-large", @"bar-back-large", 402, ^{ return Bar(400, 2, large, nil); });
  Specimen(@"bar-groups", @"bar-groups", 402, ^{ return Bar(400, 1, ^(Under *p, UINavigationController *n) {
    UIBarButtonItem *done = [[UIBarButtonItem alloc] initWithBarButtonSystemItem:UIBarButtonSystemItemDone target:nil action:nil]; UIBarButtonItem *a = Item(@"square.and.arrow.up", nil), *b = Item(@"heart", nil), *c = Item(@"folder", nil);
    p.navigationItem.leftBarButtonItem = [[UIBarButtonItem alloc] initWithBarButtonSystemItem:UIBarButtonSystemItemClose target:nil action:nil];
    p.navigationItem.rightBarButtonItems = @[done, [UIBarButtonItem fixedSpaceItemOfWidth:0], a, b, c]; p.navigationItem.subtitle = @"Subtitle"; }, ^(Under *p, UINavigationController *n) { Scrolled(p, Num(@"by", 0)); }); });
  Specimen(@"bar-disabled", @"bar-disabled", 402, ^{ return Bar(400, 1, ^(Under *p, UINavigationController *n) {
    UIBarButtonItem *done = [[UIBarButtonItem alloc] initWithBarButtonSystemItem:UIBarButtonSystemItemDone target:nil action:nil], *heart = Item(@"heart", nil), *edit = Item(nil, @"Edit");
    done.enabled = heart.enabled = edit.enabled = NO; p.navigationItem.leftBarButtonItem = edit; p.navigationItem.rightBarButtonItems = @[done, [UIBarButtonItem fixedSpaceItemOfWidth:0], heart]; }, nil); });
  Specimen(@"bar-search", @"bar-search", 402, ^{ return Bar(874, 1, ^(Under *p, UINavigationController *n) { large(p, n); p.navigationItem.searchController = [[UISearchController alloc] initWithSearchResultsController:nil]; p.navigationItem.hidesSearchBarWhenScrolling = NO;
    p.navigationItem.preferredSearchBarPlacement = Num(@"stacked", 0) ? UINavigationItemSearchBarPlacementStacked : UINavigationItemSearchBarPlacementAutomatic; }, ^(Under *p, UINavigationController *n) { Scrolled(p, Num(@"by", 0)); }); });
  Specimen(@"bar-toolbar", @"bar-toolbar", 402, ^{ return Bar(874, 1, ^(Under *p, UINavigationController *n) { n.toolbarHidden = NO;
    p.toolbarItems = Num(@"spread", 0) ? @[Item(@"archivebox", nil), [UIBarButtonItem flexibleSpaceItem], Item(@"folder", nil), [UIBarButtonItem flexibleSpaceItem], Item(@"arrowshape.turn.up.left", nil), [UIBarButtonItem flexibleSpaceItem], Item(@"square.and.pencil", nil)]
      : @[Item(@"archivebox", nil), Item(@"folder", nil), [UIBarButtonItem flexibleSpaceItem], Item(nil, @"Select"), [UIBarButtonItem flexibleSpaceItem], Item(@"square.and.pencil", nil)]; }, ^(Under *p, UINavigationController *n) { Scrolled(p, Num(@"by", 0)); }); });
}

static NSArray<UIView *> *All(UIView *v, BOOL (^is)(UIView *)) { NSMutableArray *a = [NSMutableArray new]; if (is(v)) [a addObject:v]; for (UIView *c in v.subviews) [a addObjectsFromArray:All(c, is)]; return a; }
static UINavigationController *Navigation(UIView *root) { Stage *s = (id)Find(root, ^BOOL(UIView *v) { return [v isKindOfClass:Stage.class]; }); return (id)s.shown; }
static void Each(double seconds, int times, void (^step)(int i), void (^done)(void)) {
  __block int i = 0; [NSTimer scheduledTimerWithTimeInterval:seconds repeats:YES block:^(NSTimer *t) { if (i == times) { [t invalidate]; done(); } else step(i++); }];
}
static double Seen(UIView *v) { double a = 1; for (CALayer *l = v.layer; l; l = l.superlayer) a *= l.hidden ? 0 : (l.presentationLayer ?: l).opacity; return a; }

__attribute__((constructor)) static void BarMotions(void) {
  /// What the two titles and the edge do at each place of the page.
  Motion(@"scroll", ^(UIView *root, void (^done)(void)) {
    Under *p = (id)Navigation(root).topViewController; double from = Num(@"from", -60), step = Num(@"step", 6);
    Each(0.4, (int)Num(@"times", 26), ^(int i) {
      double by = from + i * step; Scrolled(p, by);
      dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.35 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{
        NSMutableString *s = [NSMutableString stringWithFormat:@"by %6.1f bar %.1f", by, p.navigationController.navigationBar.frame.size.height];
        for (UILabel *l in All(root, ^BOOL(UIView *v) { return [v isKindOfClass:UILabel.class] && [((UILabel *)v).text isEqual:@"Title"]; })) { CALayer *q = l.layer.presentationLayer; CGRect f = [root.layer.presentationLayer convertRect:q.bounds fromLayer:q]; [s appendFormat:@" | %.0f pt x %.2f y %.2f w %.2f h %.2f seen %.3f", l.font.pointSize, f.origin.x, f.origin.y, f.size.width, f.size.height, Seen(l)]; }
        for (UIView *e in All(root, ^BOOL(UIView *v) { return [NSStringFromClass(v.class) hasSuffix:@"ScrollEdgeEffectView"]; })) [s appendFormat:@" | edge %.3f", Seen(e)];
        Say(@"%@", s); });
    }, done);
  });
  /// A push over the page and the way back: where the titles are on each frame.
  /// Which view a finger would reach at each of -points "x,y x,y": whether a bar's empty places let it through.
  Motion(@"hits", ^(UIView *root, void (^done)(void)) {
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1.5 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{
      for (NSString *at in [Arg(@"points", @"") componentsSeparatedByString:@" "]) {
        NSArray *p = [at componentsSeparatedByString:@","]; UIView *v = [root.window hitTest:CGPointMake([p[0] doubleValue], [p[1] doubleValue]) withEvent:nil]; NSMutableString *s = [NSMutableString stringWithFormat:@"%@:", at];
        for (int i = 0; v && i < 5; i++, v = v.superview) [s appendFormat:@" %@", NSStringFromClass(v.class)]; Say(s);
      }
      done();
    });
  });
  Motion(@"push", ^(UIView *root, void (^done)(void)) {
    UINavigationController *n = Navigation(root); Under *next = [Under new]; next.navigationItem.title = @"Next"; next.plain = YES; next.navigationItem.largeTitleDisplayMode = Num(@"small", 0) ? UINavigationItemLargeTitleDisplayModeNever : UINavigationItemLargeTitleDisplayModeAlways;
    __block NSMutableSet *seen = [NSMutableSet new]; __block double start = CACurrentMediaTime();
    NSTimer *t = [NSTimer scheduledTimerWithTimeInterval:1 / 60. repeats:YES block:^(NSTimer *_) {
      for (UIView *l in All(root, ^BOOL(UIView *v) { return [v isKindOfClass:UILabel.class] || [v isKindOfClass:UIImageView.class] || [NSStringFromClass(v.class) containsString:@"GlassInteraction"]; })) {
        CALayer *q = l.layer.presentationLayer; if (!q) continue; CGRect f = [root.layer.presentationLayer convertRect:q.bounds fromLayer:q]; double a = Seen(l); if (a < 0.002) continue;
        Say(@"%4.0f ms %@ %p x %.2f y %.2f w %.2f h %.2f seen %.3f", (CACurrentMediaTime() - start) * 1000, [l isKindOfClass:UILabel.class] ? ((UILabel *)l).text : NSStringFromClass(l.class), l, f.origin.x, f.origin.y, f.size.width, f.size.height, a); } }];
    [n pushViewController:next animated:YES];
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.9 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ Say(@"-- back"); start = CACurrentMediaTime(); [n popViewControllerAnimated:YES]; });
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1.8 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ [t invalidate]; (void)seen; done(); });
  });
}

/// How the small title comes once the large one has gone under the bar, and goes again.
__attribute__((constructor)) static void Titles(void) {
  Motion(@"collapse", ^(UIView *root, void (^done)(void)) {
    Under *p = (id)Navigation(root).topViewController; CGFloat rest = p.scroll.contentOffset.y;
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.4 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{
      NSArray *labels = All(root, ^BOOL(UIView *v) { return [v isKindOfClass:UILabel.class] && [((UILabel *)v).text isEqual:@"Title"]; });
      NSArray *edges = All(root, ^BOOL(UIView *v) { return [NSStringFromClass(v.class) hasSuffix:@"ScrollEdgeEffectView"]; });
      __block double start = CACurrentMediaTime(); __block NSString *last = nil;
      NSTimer *t = [NSTimer scheduledTimerWithTimeInterval:1 / 120. repeats:YES block:^(NSTimer *_) {
        NSMutableString *s = [NSMutableString stringWithFormat:@" by %.1f", p.scroll.contentOffset.y - rest];
        for (UILabel *l in labels) { CALayer *q = l.layer.presentationLayer; CGRect f = [root.layer.presentationLayer convertRect:q.bounds fromLayer:q]; [s appendFormat:@" | %.0f pt y %.2f h %.2f seen %.3f", l.font.pointSize, f.origin.y, f.size.height, Seen(l)]; }
        for (UIView *e in edges) [s appendFormat:@" | edge %.3f", Seen(e)];
        if (![s isEqual:last]) Say(@"%4.0f ms%@", (CACurrentMediaTime() - start) * 1000, s); last = s; }];
      [p.scroll setContentOffset:CGPointMake(0, rest + 90) animated:YES];
      dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.8 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ Say(@"-- back"); start = CACurrentMediaTime(); [p.scroll setContentOffset:CGPointMake(0, rest) animated:YES]; });
      dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1.6 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ [t invalidate]; done(); });
    });
  });
}

static UITabBarController *Tabs(int count, BOOL search) {
  UITabBarController *t = [UITabBarController new]; NSArray *names = @[@"Library", @"Browse", @"Radio", @"Shared", @"Profile"], *images = @[@"books.vertical", @"square.grid.2x2", @"dot.radiowaves.left.and.right", @"person.2", @"person.crop.circle"]; NSMutableArray *a = [NSMutableArray new];
  for (int i = 0; i < count; i++) [a addObject:[[UITab alloc] initWithTitle:names[i] image:[UIImage systemImageNamed:images[i]] identifier:names[i] viewControllerProvider:^(UITab *b) { Under *u = [Under new]; u.plain = Num(@"plain", 0); u.navigationItem.title = b.title; UINavigationController *n = [[UINavigationController alloc] initWithRootViewController:u]; n.navigationBar.prefersLargeTitles = YES; return n; }]];
  if (search) [a addObject:[[UISearchTab alloc] initWithViewControllerProvider:^(UITab *b) { Under *u = [Under new]; u.navigationItem.title = b.title; u.navigationItem.searchController = [[UISearchController alloc] initWithSearchResultsController:nil]; return [[UINavigationController alloc] initWithRootViewController:u]; }]];
  t.tabs = a; ((UITab *)a[1]).badgeValue = @"3"; t.tabBarMinimizeBehavior = UITabBarMinimizeBehaviorOnScrollDown; if (search && Num(@"apart", 1)) t.prominentTabIdentifier = ((UITab *)a.lastObject).identifier; if (Num(@"sidebar", 0)) t.mode = UITabBarControllerModeTabSidebar; if (Num(@"open", 0)) t.sidebar.hidden = NO; return t;
}

__attribute__((constructor)) static void TabBars(void) {
  UIView *(^stage)(UITabBarController *, void (^)(UITabBarController *)) = ^(UITabBarController *t, void (^then)(UITabBarController *)) { Stage *s = StageOf(Num(@"across", 402), Num(@"high", 874), t); s.at = 0; __weak UITabBarController *w = t; if (then) s.then = ^{ dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.3 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ then(w); }); }; return (UIView *)s; };
  Specimen(@"tabs-three", @"tabs-three", 0, ^{ return stage(Tabs(3, NO), nil); });
  Specimen(@"tabs-five", @"tabs-five", 0, ^{ return stage(Tabs(5, NO), nil); });
  Specimen(@"tabs-search", @"tabs-search", 0, ^{ return stage(Tabs(3, YES), nil); });
  Specimen(@"tabs-searching", @"tabs-searching", 0, ^{ return stage(Tabs(3, YES), ^(UITabBarController *t) { t.selectedTab = t.tabs.lastObject; }); });
  Specimen(@"tabs-small", @"tabs-small", 0, ^{ return stage(Tabs(3, YES), ^(UITabBarController *t) { Under *u = (id)((UINavigationController *)t.selectedViewController).topViewController; for (int i = 0; i < 2; i++) dispatch_after(dispatch_time(DISPATCH_TIME_NOW, i * 0.5 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ Say(@"scrolls %d", [u.scroll accessibilityScroll:UIAccessibilityScrollDirectionDown]); }); }); });
}

/// What becomes of an iPad's sidebar when the page under it shows an alert or a sheet, and (-turns 1) when it is turned upright with both open,
/// or (-alone 1) with the sidebar alone. It turns only as an app that asks for the full screen: UIRequiresFullScreen in Info.plist.
static void Turn(UIWindow *w, BOOL side, void (^then)(void)) {
  [w.windowScene requestGeometryUpdateWithPreferences:[[UIWindowSceneGeometryPreferencesIOS alloc] initWithInterfaceOrientations:side ? UIInterfaceOrientationMaskLandscapeRight : UIInterfaceOrientationMaskPortrait] errorHandler:^(NSError *e) { Say(@"can't turn: %@", e.localizedDescription); }];
  dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1.5 * NSEC_PER_SEC), dispatch_get_main_queue(), then);
}
__attribute__((constructor)) static void Covers(void) {
  Motion(@"covered", ^(UIView *root, void (^done)(void)) {
    UIWindow *w = root.window; UITabBarController *t = Tabs(3, NO); t.mode = UITabBarControllerModeTabSidebar; w.rootViewController = t;
    void (^say)(NSString *) = ^(NSString *when) {
      Say(@"%@: window %.0f x %.0f, sidebar %@, presents %@", when, w.bounds.size.width, w.bounds.size.height, t.sidebar.hidden ? @"hidden" : @"shown", t.presentedViewController.class ?: t.selectedViewController.presentedViewController.class);
      Shoot(w, [when stringByReplacingOccurrencesOfString:@" " withString:@"-"]);
    };
    void (^present)(void) = ^{
      UIViewController *over = t.selectedViewController, *shows;
      if (Num(@"sheet", 0)) { shows = [UINavigationController new]; shows.view.backgroundColor = UIColor.systemYellowColor; shows.modalPresentationStyle = UIModalPresentationFormSheet; }
      else { UIAlertController *a = [UIAlertController alertControllerWithTitle:@"New Box" message:nil preferredStyle:UIAlertControllerStyleAlert]; [a addTextFieldWithConfigurationHandler:nil]; [a addAction:[UIAlertAction actionWithTitle:@"Add" style:UIAlertActionStyleDefault handler:nil]]; shows = a; }
      [over presentViewController:shows animated:YES completion:nil];
    };
    BOOL side = Num(@"turns", 0), alone = Num(@"alone", 0);
    Turn(w, side, ^{ t.sidebar.hidden = NO; Each(1.5, 6, ^(int i) {
      if (i == 0) { say(@"0 open"); if (!alone) present(); }
      if (i == 1) { say(@"1 presented"); if (side) Turn(w, NO, ^{}); }
      if (i == 2 && side) say(@"2 turned upright");
      if (i == 3) { say(@"3 before it goes"); [t dismissViewControllerAnimated:YES completion:nil]; }
      if (i == 4) { say(@"4 gone"); if (side) Turn(w, YES, ^{}); }
      if (i == 5 && side) say(@"5 turned back");
    }, done); });
  });
}

static UISheetPresentationController *s_sheet;
static UIViewController *Present(UIViewController *over, NSString *detent, BOOL grabber) {
  Under *u = [Under new]; u.plain = YES; u.navigationItem.title = @"Sheet"; u.navigationItem.leftBarButtonItem = [[UIBarButtonItem alloc] initWithBarButtonSystemItem:UIBarButtonSystemItemClose target:nil action:nil]; u.navigationItem.rightBarButtonItem = [[UIBarButtonItem alloc] initWithBarButtonSystemItem:UIBarButtonSystemItemDone target:nil action:nil];
  UINavigationController *n = [[UINavigationController alloc] initWithRootViewController:u]; if (Num(@"form", 0)) n.modalPresentationStyle = UIModalPresentationFormSheet; if (Num(@"cover", 0)) n.modalPresentationStyle = UIModalPresentationFullScreen;
  UISheetPresentationController *s = s_sheet = n.sheetPresentationController; s.prefersGrabberVisible = grabber;
  s.detents = @[[UISheetPresentationControllerDetent customDetentWithIdentifier:@"low" resolver:^CGFloat(id<UISheetPresentationControllerDetentResolutionContext> c) { return 200; }], UISheetPresentationControllerDetent.mediumDetent, UISheetPresentationControllerDetent.largeDetent];
  if (Num(@"single", 0)) s.detents = @[UISheetPresentationControllerDetent.largeDetent]; // with three an iPad's UIKit lays a large sheet out for ever
  s.selectedDetentIdentifier = [detent isEqual:@"medium"] ? UISheetPresentationControllerDetentIdentifierMedium : [detent isEqual:@"large"] ? UISheetPresentationControllerDetentIdentifierLarge : @"low";
  [over presentViewController:n animated:Num(@"slides", 0) completion:nil]; return n;
}
static void Tell(UIView *v, int depth) {
  CALayer *q = v.layer.presentationLayer ?: v.layer; CALayer *w = v.window.layer; CGRect f = [(w.presentationLayer ?: w) convertRect:q.bounds fromLayer:q];
  NSString *more = @""; if (@available(iOS 26, *)) more = [NSString stringWithFormat:@"%.1f %.1f", [v effectiveRadiusForCorner:UIRectCornerTopLeft], [v effectiveRadiusForCorner:UIRectCornerBottomLeft]];
  if (depth < (int)Num(@"deep", 9)) Say(@"%*s%@ [%.2f %.2f %.2f %.2f] radius %.1f corners %@ alpha %.3f fill %@%@", depth, "", v.class, f.origin.x, f.origin.y, f.size.width, f.size.height, q.cornerRadius, more, q.opacity, Hex(v.backgroundColor, v.traitCollection), v.hidden ? @" hidden" : @"");
  for (UIView *c in v.subviews) if (depth < (int)Num(@"deep", 9)) Tell(c, depth + 1);
}

__attribute__((constructor)) static void Sheets(void) {
  for (NSString *k in @[@"low", @"medium", @"large"]) Specimen([@"sheet-" stringByAppendingString:k], [@"sheet-" stringByAppendingString:k], 0, ^{
    Under *behind = [Under new]; behind.plain = Num(@"plain", 0); behind.navigationItem.title = @"Behind"; Stage *s = StageOf(Num(@"across", 402), Num(@"high", 874), [[UINavigationController alloc] initWithRootViewController:behind]); s.at = 0; __weak Stage *w = s;
    s.then = ^{ [Over(w.superview) addChildViewController:behind.navigationController]; Present(Over(w.superview), k, Num(@"grabber", 1)); dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.8 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ if (!Arg(@"motion", nil)) Tell(w.window, 0); }); }; return (UIView *)s; });
  Motion(@"detents", ^(UIView *root, void (^done)(void)) {
    UIView *v = s_sheet.presentedView; NSArray *to = @[UISheetPresentationControllerDetentIdentifierLarge, @"low", UISheetPresentationControllerDetentIdentifierMedium];
    UIView *dim = Find(root.window, ^BOOL(UIView *x) { return [NSStringFromClass(x.class) containsString:@"Dimming"]; });
    Say(@"dimming %@", dim);
    for (int i = 0; i < 3; i++) dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (0.2 + i * 1.2) * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ Say(@"-- to %@", to[i]);
      Follow(@"sheet", v.layer, 1); Follow(@"behind", root.layer, 1); if (dim) Follow(@"dim", dim.layer, 1); [s_sheet animateChanges:^{ s_sheet.selectedDetentIdentifier = to[i]; }]; });
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 3.9 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ Say(@"-- away"); Follow(@"sheet", v.layer, 0.9); [root.window.rootViewController dismissViewControllerAnimated:YES completion:nil]; });
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 5 * NSEC_PER_SEC), dispatch_get_main_queue(), done);
  });
}

__attribute__((constructor)) static void Refreshes(void) {
  Specimen(@"refresh", @"refresh", 402, ^{ return Bar(500, 1, ^(Under *p, UINavigationController *n) { n.navigationBar.prefersLargeTitles = Num(@"large", 1); }, ^(Under *p, UINavigationController *n) {
    UIRefreshControl *r = [UIRefreshControl new]; p.scroll.refreshControl = r; double pull = Num(@"pull", 0); if (!pull && !Num(@"by", 0)) [r beginRefreshing]; CGFloat to = -p.scroll.adjustedContentInset.top - (pull ?: 60);
    if (!Arg(@"motion", nil)) [NSTimer scheduledTimerWithTimeInterval:0.01 repeats:YES block:^(NSTimer *t) { p.scroll.contentOffset = CGPointMake(0, to); }]; }); });
  /// What the spinner looks like at each place of a pull, then turning, then as it ends.
  Motion(@"pull", ^(UIView *root, void (^done)(void)) {
    Under *p = (id)Navigation(root).topViewController; UIRefreshControl *r = p.scroll.refreshControl; [r endRefreshing]; CGFloat rest = -p.navigationController.navigationBar.frame.size.height - 62;
    Each(0.12, (int)Num(@"times", 30), ^(int i) { double by = i * Num(@"step", 6); p.scroll.contentOffset = CGPointMake(0, rest - by); [p.view layoutIfNeeded];
      dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 0.08 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ Say(@"-- pulled %.0f inset %.1f control %@", by, p.scroll.adjustedContentInset.top, NSStringFromCGRect(r.frame)); if (Num(@"tell", 1)) Tell(r, 0); if (Num(@"shoot", 0)) Shoot(root, [NSString stringWithFormat:@"pull-%.0f", by]); }); }, ^{
      Scrolled(p, 0); [r beginRefreshing]; Follow(@"control", r.layer, 1); UIView *c = Find(r, ^BOOL(UIView *v) { return v != r && [NSStringFromClass(v.class) containsString:@"Content"]; }); if (c) Follow(@"content", c.layer, 1);
      dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ Say(@"-- turning inset %.1f offset %.1f", p.scroll.adjustedContentInset.top, p.scroll.contentOffset.y); Tell(r, 0); [r endRefreshing]; Say(@"-- ends"); Follow(@"content", c.layer, 1.4); Follow(@"scroll", p.scroll.layer, 1.4); });
      dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 2.6 * NSEC_PER_SEC), dispatch_get_main_queue(), done); }); });
}
