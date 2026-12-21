// MudTail Video: Arabic texts. The ad labels (video.ad.*) are proposals that an Arabic editor still has to confirm
// (design doc §8 and open question 4). Keys missing here fall back to English.

export const VIDEO_PLAYER_AR = {
  'video.label': 'مشغّل الفيديو', 'video.labelTitled': 'فيديو: {title}', 'video.controls': 'عناصر التحكم في الفيديو',
  'video.play': 'تشغيل', 'video.pause': 'إيقاف مؤقت', 'video.mute': 'كتم الصوت', 'video.unmute': 'تشغيل الصوت',
  'video.captions': 'الترجمة', 'video.fullscreen': 'ملء الشاشة', 'video.exitFullscreen': 'إنهاء ملء الشاشة',
  'video.seek': 'التقديم والترجيع', 'video.live': 'مباشر', 'video.resumes': 'يُستأنف الفيديو',
  'video.ad.label': 'إعلان', 'video.ad.ofCount': '{label} {n} من {count} · {time}', 'video.ad.single': '{label} · {time}',
  'video.ad.skip': 'تخطي الإعلان', 'video.ad.skipIn': 'تخطٍ خلال {n}', 'video.ad.visit': 'زيارة المعلن',
  'video.ad.close': 'إغلاق الإعلان', 'video.ad.sponsored': 'برعاية', 'video.ad.region': 'إعلان',
  'video.ad.networkPreview': 'يظهر هنا إعلان من Google',
  'video.ad.announce': 'إعلان، {n} ثانية',
};

export const VIDEO_EDITOR_AR = Object.fromEntries(Object.entries({
  title: 'فواصل الإعلانات في الفيديو', video: 'الفيديو', load: 'تحميل', unsaved: 'تغييرات غير محفوظة', undo: 'تراجع', redo: 'إعادة',
  preview: 'معاينة', previewTitle: 'معاينة (بلا تتبّع)', save: 'حفظ', close: 'إغلاق',
  addPre: '+ إعلان قبل الفيديو', addMid: '+ إعلان عند المؤشر', addOverlay: '+ إعلان فوق الفيديو عند المؤشر', addPost: '+ إعلان بعد الفيديو',
  timeline: 'خط زمني لفواصل الإعلانات', inspector: 'إعدادات الفاصل', ads: 'إعلان',
  'slot.pre': 'قبل الفيديو', 'slot.mid': 'أثناء الفيديو', 'slot.post': 'بعد الفيديو', 'slot.overlay': 'فوق الفيديو',
  id: 'المعرّف', offset: 'الوقت (د:ث أو ثوانٍ أو ٪)', duration: 'مدة الظهور (ث)', place: 'الموضع', size: 'الحجم',
  seekTo: 'انتقال', deleteBreak: 'حذف الفاصل', pod: 'الإعلانات في هذا الفاصل', addAd: '+ إضافة إعلان',
  'type.image': 'صورة', 'type.gif': 'GIF', 'type.video': 'فيديو', 'type.html': 'بطاقة HTML', 'type.ima': 'إعلان Google (IMA)', tagUrl: 'رابط وسم VAST',
  fallbackOnly: 'يُعرض فقط إذا لم يظهر الإعلان السابق',
  moveUp: 'تحريك لأعلى', moveDown: 'تحريك لأسفل', removeAd: 'إزالة الإعلان', html: 'HTML (معزول)', src: 'رابط المصدر',
  pick: 'اختيار من المكتبة…', alt: 'النص البديل (مطلوب)', poster: 'إطار ثابت (لتقليل الحركة)', adDuration: 'المدة (ث)',
  skip: 'قابل للتخطي', skipPolicy: 'إعداد الموقع', skipCustom: 'بعد…', skipNever: 'غير قابل للتخطي', skipAfter: 'التخطي بعد (ث)',
  clickUrl: 'رابط النقر', advertiser: 'المعلن', label: 'التسمية (فارغة: «إعلان»)',
  empty: 'أضف فاصلًا بالأزرار أسفل الفيديو، أو اختر فاصلًا على الخط الزمني.', needVideo: 'حمّل الفيديو أولًا ليكون للفاصل وقت.',
}).map(([k, v]) => [`video.editor.${k}`, v]));

export const VIDEO_AR = { ...VIDEO_PLAYER_AR, ...VIDEO_EDITOR_AR };
