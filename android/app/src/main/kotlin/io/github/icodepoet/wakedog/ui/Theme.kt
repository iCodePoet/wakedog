package io.github.icodepoet.wakedog.ui

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color

private val Light = lightColorScheme(
    primary = Color(0xFF8A4B08),
    onPrimary = Color.White,
    primaryContainer = Color(0xFFFFDDB8),
    onPrimaryContainer = Color(0xFF2D1600),
    secondaryContainer = Color(0xFFE3D3C2),
    onSecondaryContainer = Color(0xFF2D1600),
    background = Color(0xFFFFF9F3),
    onBackground = Color(0xFF211A14),
    surface = Color(0xFFFFF9F3),
    onSurface = Color(0xFF211A14),
    surfaceContainerHighest = Color(0xFFF3E9DF),
    surfaceVariant = Color(0xFFEBDFD2),
    onSurfaceVariant = Color(0xFF55483B),
    outline = Color(0xFF87786A),
)

private val Dark = darkColorScheme(
    primary = Color(0xFFFFB869),
    onPrimary = Color(0xFF4A2800),
    primaryContainer = Color(0xFF693C00),
    onPrimaryContainer = Color(0xFFFFDDB8),
    secondaryContainer = Color(0xFF55473A),
    onSecondaryContainer = Color(0xFFFFDDB8),
    background = Color(0xFF17120E),
    onBackground = Color(0xFFEDE0D5),
    surface = Color(0xFF17120E),
    onSurface = Color(0xFFEDE0D5),
    surfaceContainerHighest = Color(0xFF2B241D),
    surfaceVariant = Color(0xFF41372D),
    onSurfaceVariant = Color(0xFFD6C4B3),
    outline = Color(0xFF9E8E7F),
)

@Composable
fun WakeDogTheme(content: @Composable () -> Unit) =
    MaterialTheme(colorScheme = if (isSystemInDarkTheme()) Dark else Light, content = content)
