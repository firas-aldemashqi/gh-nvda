# The accessibility tree of the assistant screen

What NVDA should see, in reading order, when the assistant section is open. Every control carries one
Arabic automation name; the tab order below is the order the tree lists them.

## The screen

| Tab | Control | Arabic name | Notes |
| --- | --- | --- | --- |
| — | Heading, level 1 | المساعد | the screen's title |
| 0 | Read-only text field | الحالة | one sentence: what the assistant is doing, or what happened |
| 1 | List | سجل المحادثة | one row per turn; a row is «أنت: …» or «المساعد: …» and is cut at 70 characters |
| 2 | Read-only text field | نص الرسالة المحددة | the full text of the selected row, as one block |
| 3 | Multi-line text field | حقل الرسالة | where the next message is typed; Enter makes a new line |
| 4 | Button | إرسال | also Ctrl+Enter from anywhere on the screen |
| 5 | Button | إيقاف | enabled only while a reply streams |
| 6 | Button | مسح المحادثة | asks a yes or no question first |
| 7 | Button | اشرح الملف المفتوح | enabled only when a file with text is the last thing on screen |
| 8 | Button | لخّص التغييرات الحالية | enabled only when a diff is the last thing on screen |
| 9 | Button | اقترح رسالة إيداع | enabled only when a diff is the last thing on screen |
| 10 | Expander | إعدادات المساعد | collapsed by default |

Inside the expander:

| Tab | Control | Arabic name |
| --- | --- | --- |
| 11 | Check box | المساعد مفعّل |
| 12 | Combo box | المزوّد |
| 13 | List | ترتيب النماذج، ويُجرَّب الأول أولًا |
| 14 | Button | تحميل النماذج |
| 15 | Button | تقديم النموذج |
| 16 | Button | تأخير النموذج |
| 17 | Read-only text field | حقل مفتاح المزوّد (its text says whether a key is stored) |
| 18 | Password field | حقل مفتاح المزوّد |
| 19 | Button | حفظ المفتاح / استبدال المفتاح |
| 20 | Button | حذف المفتاح |

## What is announced, and when

- Opening the section: «المساعد جاهز. اكتب رسالتك ثم اضغط إرسال.»
- A send: «جارٍ إرسال الرسالة.» then, at the first piece of text, «بدأ الرد من <المزوّد>.» exactly once.
- The end: «انتهى الرد.» The answer itself is in the pane under the list; the reader moves to it when
  they want it. The transcript is **not** a live region, so no announcement fires per token.
- A stop: «تم إيقاف الرد.» and whatever had arrived stays in the transcript.
- A failure: one sentence naming what happened and what can be done, announced assertively.
- Before a ready action sends: «سأرسل <نص الملف …> إلى <المزوّد>.» so nothing leaves the machine
  without the user hearing what it is.
- A company that cannot answer: a yes or no dialog whose question is a read-only field that takes focus,
  naming the company the user is on and the company it would move to. Escape and «إلغاء» refuse.

## What is deliberately absent

- No spinner, no per-token text, no live region on the transcript or on the answer.
- No error text from the provider: a failure is one Arabic sentence, and the provider's own words stay
  in the log.
- No key anywhere on screen: the field is a password field, it is emptied when the key is stored, and
  the only thing shown afterwards is whether a key is configured.

## The permissions dialog

Opened from «صلاحيات الوكيل» in the assistant's settings section, and by the review dialog's first
button. One window, title «صلاحيات الوكيل», six rows in this order, each a check box whose name is the
permission and whose automation name carries its sentence as well:

| Row | Permission | What it allows |
| --- | --- | --- |
| 1 | الدمج في الفرع الرئيسي | merging a pull request into the default branch |
| 2 | الكتابة على الفرع الرئيسي | writing a file straight onto the default branch |
| 3 | إنشاء الفروع والإيداع عليها | creating a branch, committing to it, opening a pull request from it |
| 4 | تشغيل سير العمل على جيت هاب | triggering a workflow run |
| 5 | التعليق على البلاغات وطلبات الدمج | commenting on an issue or a pull request |
| 6 | قراءة الملفات والسجلات | reading repository files and workflow logs |

Focus lands on the first row. Tab order is the row order, then «موافق», then «إلغاء». Every row starts
off on a fresh install. OK applies the whole dialog and says in one sentence how many permissions are
granted now; Cancel or Escape changes nothing.

## The three-day review

On opening the assistant, if something is granted and the last review is three days old or older, one
window appears: title «مراجعة صلاحيات الوكيل», then a read-only field holding one line per granted
permission - its name and its sentence - and the question «هل تريد تغيير هذه الصلاحيات أم أنك موافق
عليها؟». Two buttons: «فتح صلاحيات الوكيل» opens the dialog above, «موافق، لا تغيير» dismisses and
restarts the three days. Focus lands on the text field. Dismissing changes no grant. With nothing
granted the window never appears.


## What the assistant does to the repository

The assistant can act on GitHub as well as read, and every action is behind the permission dialog above.
When it acts, the answer itself carries one line per action, in the order they happened, and the screen
reads the answer once when it ends. Each line is one sentence:

| Situation | What is read |
| --- | --- |
| a file was read | «تم تنفيذ الإجراء: قراءة الملف …» then the file's text |
| a file was committed | «تم إيداع الملف … على الفرع … في المستودع ….» |
| a comment was added | «تم التعليق على الرقم … في المستودع ….» |
| a pull request was merged | «تم دمج طلب الدمج … في المستودع ….» |
| a branch was created | «تم إنشاء الفرع … من الفرع … في المستودع ….» |
| a pull request was opened | «تم فتح طلب الدمج رقم … كمسودة من الفرع … إلى الفرع … في المستودع ….»، وبلا كلمة «كمسودة» إذا طُلب صراحة أن يكون جاهزا |
| a workflow was started | «تم بدء سير العمل … على الفرع … في المستودع …، ورقم التشغيل ….»، ثم عنوان التشغيل |
| a workflow run was read | «تم تنفيذ الإجراء: قراءة سير العمل … في المستودع …» then its status |
| the permission is missing | the action and the permission it needed, in one sentence |
| this build cannot do it | «لا يستطيع المساعد تنفيذ هذا الإجراء في هذه النسخة: …. ما يستطيعه الآن: ….» |

The last two are the ones a reader needs most: a refusal always names the permission, and an action this
build does not carry says so and says what it can do instead. Every action the assistant declares is
carried now, so the last row is a guard for a later build rather than a limit of this one.

No tool call opens a window, moves focus or changes the transcript's live region. The transcript still
announces the start of an answer and its end, never a line at a time.
