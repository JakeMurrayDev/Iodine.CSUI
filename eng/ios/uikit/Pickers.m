#import "Specimens.h"

@interface Words : NSObject <UIPickerViewDataSource, UIPickerViewDelegate> @property NSArray<NSArray<NSString *> *> *columns; @end
@implementation Words
- (NSInteger)numberOfComponentsInPickerView:(UIPickerView *)p { return self.columns.count; }
- (NSInteger)pickerView:(UIPickerView *)p numberOfRowsInComponent:(NSInteger)c { return self.columns[c].count; }
- (NSString *)pickerView:(UIPickerView *)p titleForRow:(NSInteger)r forComponent:(NSInteger)c { return self.columns[c][r]; }
@end
static NSMutableArray *s_kept;
static UIPickerView *Wheel(NSArray *columns, int row) {
  UIPickerView *p = [UIPickerView new]; Words *w = [Words new]; w.columns = columns; if (!s_kept) s_kept = [NSMutableArray new]; [s_kept addObject:w];
  p.dataSource = w; p.delegate = w; for (int c = 0; c < columns.count; c++) [p selectRow:row inComponent:c animated:NO]; return p;
}
static NSArray *Fruit(void) { return @[@"Apple", @"Banana", @"Cherry", @"Damson", @"Elderberry", @"Fig", @"Grape", @"Hazelnut", @"Ilama"]; }
static UIDatePicker *Date(UIDatePickerMode mode, UIDatePickerStyle style) {
  UIDatePicker *d = [UIDatePicker new]; d.locale = [NSLocale localeWithLocaleIdentifier:@"en_US"]; d.timeZone = [NSTimeZone timeZoneWithName:@"UTC"]; d.calendar = [NSCalendar calendarWithIdentifier:NSCalendarIdentifierGregorian];
  d.datePickerMode = mode; d.preferredDatePickerStyle = style; d.date = [NSDate dateWithTimeIntervalSince1970:1741858200]; return d;
}

__attribute__((constructor)) static void Pickers(void) {
  Specimen(@"wheels", @"wheel", 320, ^{ return Wheel(@[Fruit()], 4); });
  Specimen(@"wheels", @"wheel-2", 320, ^{ return Wheel(@[Fruit(), @[@"1", @"2", @"3", @"4", @"5", @"6", @"7", @"8", @"9"]], 4); });
  Specimen(@"wheels", @"wheel-start", 320, ^{ return Wheel(@[Fruit()], 0); });
  Specimen(@"dates", @"date-compact", 0, ^{ return Date(UIDatePickerModeDate, UIDatePickerStyleCompact); });
  Specimen(@"dates", @"time-compact", 0, ^{ return Date(UIDatePickerModeTime, UIDatePickerStyleCompact); });
  Specimen(@"dates", @"date-time-compact", 0, ^{ return Date(UIDatePickerModeDateAndTime, UIDatePickerStyleCompact); });
  Specimen(@"date-wheels", @"date-wheels", 320, ^{ return Date(UIDatePickerModeDate, UIDatePickerStyleWheels); });
  Specimen(@"date-wheels", @"time-wheels", 320, ^{ return Date(UIDatePickerModeTime, UIDatePickerStyleWheels); });
  Specimen(@"date-wheels", @"date-time-wheels", 320, ^{ return Date(UIDatePickerModeDateAndTime, UIDatePickerStyleWheels); });
  Specimen(@"calendars", @"calendar", 330, ^{ return Date(UIDatePickerModeDate, UIDatePickerStyleInline); });
  Specimen(@"calendars", @"calendar-time", 330, ^{ return Date(UIDatePickerModeDateAndTime, UIDatePickerStyleInline); });
  Specimen(@"calendar-now", @"calendar-now", 330, ^{ UIDatePicker *d = Date(UIDatePickerModeDate, UIDatePickerStyleInline); d.date = NSDate.date; return d; });
  Specimen(@"calendar-now", @"calendar-near", 330, ^{ UIDatePicker *d = Date(UIDatePickerModeDate, UIDatePickerStyleInline); d.date = [NSDate.date dateByAddingTimeInterval:-86400 * 3]; return d; });
  Specimen(@"color-wells", @"color-well", 0, ^{ UIColorWell *w = [UIColorWell new]; w.selectedColor = UIColor.systemTealColor; return w; });
}
