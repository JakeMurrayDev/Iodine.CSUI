# SDL's library calls its Java classes by name, which the shrinker can't see.
-keep class org.libsdl.app.** { *; }
