package io.github.icodepoet.wakedog

/** Marks what is only public for the WakeDog app. It can change or disappear in any version. */
@RequiresOptIn("This is internal to WakeDog and can change in any version.", RequiresOptIn.Level.ERROR)
@Retention(AnnotationRetention.BINARY)
annotation class InternalWakeDogApi
